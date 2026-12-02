using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    private const string PostedVersion = "AAAAAAAAAAI=";

    [AvaloniaTheory]
    [InlineData(DocumentStatus.Draft)]
    [InlineData(DocumentStatus.Posted)]
    public async Task SalesPostButtonDispatchesOnceAndServerRowReopensThePendingEditorForExactRecovery(DocumentStatus listedStatus)
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-post-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = new DraftScope(PendingOperation.CanonicalOrigin(current.Profile.Origin), current.Profile.Name,
            current.Identity.UserId);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new SalesDrafts(local);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        var draft = PostableSale();
        var posted = draft with
        {
            Status = DocumentStatus.Posted, Version = PostedVersion, PostedAtUtc = "2026-12-02T03:00:00Z",
            TotalAmount = 30m, TotalCost = 11m, GrossProfit = 19m,
        };
        var transport = new PostTransport(draft);
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        var posts = new SalesPostService(transport, coordinator);
        var writes = new SalesDraftService(null!, null!);
        var reads = new CatalogReads
        {
            ReadSale = id => { Assert.Equal(draft.SaleId, id); return Task.FromResult(transport.Server); }
        };
        const string key = "sales/post-test";
        using var editor = new SalesEditorViewModel(session, reads, writes, posts, drafts, scope, key,
            SalesEdit.FromServer(draft, CultureInfo.InvariantCulture), readOnly: false, isNew: false,
            hasExistingDraft: false, serverTotal: draft.TotalAmount);
        editor.SetOnline(current.Generation);
        var view = new SalesEditorView(editor);
        var window = new Window { Content = view, Width = 900, Height = 650 };
        window.Show();
        try
        {
            var button = view.FindControl<Button>("PostButton")!;
            var command = Assert.IsAssignableFrom<IAsyncRelayCommand>(button.Command);
            Assert.True(button.IsEnabled);
            var cancelled = command.ExecuteAsync(null);
            AnswerConfirmation("KeepEditing");
            await cancelled;
            Assert.Equal(0, transport.Writes);

            var posting = command.ExecuteAsync(null);
            AnswerConfirmation("DiscardEdits");
            var identity = await transport.Dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(command.CanExecute(null));
            await command.ExecuteAsync(null);
            Assert.Equal(1, transport.Writes);
            Assert.Equal(Version, transport.OriginalVersion);
            Assert.Equal(identity, await journal.ReadAsync(scope.Origin, default));
            Assert.Equal(identity, (await drafts.ReadAsync(scope, key, default))!.PendingIdentity);

            transport.FirstResponse.SetResult(null);
            await posting;
            Assert.True(editor.HasPending);
            Assert.Contains(identity.OperationId.ToString("D"), editor.PostOperation, StringComparison.Ordinal);
            Assert.False(editor.CanEdit);

            transport.Server = posted;
            transport.Outcome = new OperationEvidence(identity, OperationOutcomeState.Committed, posted.SaleId)
            {
                SalesPost = new(posted.SaleId, DateTimeOffset.Parse(posted.PostedAtUtc!, CultureInfo.InvariantCulture), PostedVersion)
            };

            SaleDetail? reloadDetail = null;
            var reopenedReads = new CatalogReads
            {
                ReadSales = _ => Task.FromResult(new SalesPage(
                    [Summary(posted.SaleId) with { Status = listedStatus }], null, null)),
                ReadSale = _ => reloadDetail is { } detail ? Task.FromResult(detail)
                    : Task.FromException<SaleDetail>(new ClientApiException(ApiFailure.Forbidden, "Auth.Forbidden", 403)),
            };
            Assert.True(await drafts.TrySaveAsync(scope, "sales/earlier-key", null,
                SalesEdit.FromServer(draft, CultureInfo.InvariantCulture), default));
            using var workspace = new SalesWorkspaceViewModel(session, reopenedReads, drafts, local, writes, posts);
            workspace.SetScope(scope, current.Generation);
            long? attemptedActivation = null;
            workspace.ActivateExisting = (_, id) =>
            {
                attemptedActivation = id;
                return id.HasValue;
            };
            SalesEditorViewModel? opened = null;
            workspace.OpenRequested += vm => opened = vm;
            await workspace.SearchCommand.ExecuteAsync(null);
            workspace.SelectedSale = Assert.Single(workspace.Sales);
            await workspace.OpenSaleCommand.ExecuteAsync(null);
            using var reopened = Assert.IsType<SalesEditorViewModel>(opened);
            Assert.Equal(key, reopened.Key);
            Assert.True(reopened.HasPending);
            Assert.False(reopened.PostCommand.CanExecute(null));
            Assert.Equal(1, transport.Writes);

            Assert.Null(attemptedActivation);
            await workspace.RefreshDraftsCommand.ExecuteAsync(null);
            workspace.SelectedDraft = Assert.Single(workspace.SavedDrafts, item => item.Key == key);
            await workspace.OpenDraftCommand.ExecuteAsync(null);
            Assert.Null(attemptedActivation);
            Assert.Equal(key, opened!.Key);
            opened.Dispose();

            await reopened.CheckCommand.ExecuteAsync(null);
            Assert.False(reopened.HasPending);
            Assert.True(reopened.ReadOnly);
            Assert.True(reopened.CanReload);
            Assert.Null(reopened.ServerCost);
            Assert.Contains("đã xác nhận ghi sổ", reopened.Message, StringComparison.Ordinal);
            var receiptBaseline = Assert.IsType<SalesEdit>(await drafts.ReadAsync(scope, key, default));
            Assert.True(receiptBaseline.IsPosted);
            Assert.Equal(PostedVersion, receiptBaseline.OriginalVersion);
            Assert.Null(receiptBaseline.PendingIdentity);
            Assert.Null(await journal.ReadAsync(scope.Origin, default));

            // Reopen after WEB5 no longer provides a result. An ordinary detail read
            // can fill in the server amounts because the receipt transition is durable.
            reopened.Dispose();
            transport.Outcome = null;
            opened = null;
            await workspace.RefreshDraftsCommand.ExecuteAsync(null);
            workspace.SelectedDraft = Assert.Single(workspace.SavedDrafts, item => item.Key == key);
            await workspace.OpenDraftCommand.ExecuteAsync(null);
            Assert.Null(attemptedActivation);
            using var restored = Assert.IsType<SalesEditorViewModel>(opened);
            Assert.Equal(key, restored.Key);
            Assert.False(restored.CheckCommand.CanExecute(null));
            Assert.False(restored.PostCommand.CanExecute(null));
            Assert.False(restored.SubmitCommand.CanExecute(null));
            Assert.True(restored.ReadOnly);
            SaleDetail[] mismatches = [
                posted with { Status = DocumentStatus.Draft },
                posted with { SaleId = posted.SaleId + 1 },
                posted with { Version = Version },
            ];
            foreach (var mismatch in mismatches)
            {
                reloadDetail = mismatch;
                await restored.ReloadServerAsync();
                Assert.True(restored.ReadOnly);
                Assert.False(restored.PostCommand.CanExecute(null));
                Assert.Null(restored.ServerCost);
                Assert.Contains("không khớp với phiên bản phiếu đã ghi sổ", restored.Message, StringComparison.Ordinal);
                Assert.Equal(PostedVersion, (await drafts.ReadAsync(scope, key, default))!.OriginalVersion);
            }

            reloadDetail = posted;
            await restored.ReloadServerAsync();
            Assert.Equal(posted.TotalAmount, restored.ServerTotal);
            Assert.Equal(posted.TotalCost, restored.ServerCost);
            Assert.Equal(1, transport.RecoveryReads);
            Assert.Equal(1, transport.Writes);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray())
                dialog.Close();
            window.Close();
        }

        void AnswerConfirmation(string buttonName)
        {
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Ghi sổ phiếu bán", dialog.Title);
            dialog.GetVisualDescendants().OfType<Button>().Single(item => item.Name == buttonName)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    [AvaloniaFact]
    public async Task SalesPostPreservesEditsAlreadySavedLocallyAndDoesNotPostTheOlderServerDraft()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-post-dirty-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = new DraftScope(PendingOperation.CanonicalOrigin(current.Profile.Origin), current.Profile.Name,
            current.Identity.UserId);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new SalesDrafts(local);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        var draft = PostableSale();
        var transport = new PostTransport(draft);
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        var reads = new CatalogReads { ReadSale = _ => Task.FromResult(draft) };
        var original = SalesEdit.FromServer(draft, CultureInfo.InvariantCulture);
        const string key = "sales/locally-edited";
        using (var editor = new SalesEditorViewModel(session, reads, null!,
            new SalesPostService(transport, coordinator), drafts, scope, key, original,
            readOnly: false, isNew: false, hasExistingDraft: false, serverTotal: draft.TotalAmount))
        {
            editor.SetOnline(current.Generation);
            editor.Note = "Thay đổi chỉ lưu cục bộ";
            Assert.False(editor.PostCommand.CanExecute(null));
            Assert.True(await editor.SaveLocalAsync());
        }

        var saved = Assert.IsType<SalesEdit>(await drafts.ReadAsync(scope, key, default));
        using var reopened = new SalesEditorViewModel(session, reads, null!,
            new SalesPostService(transport, coordinator), drafts, scope, key, saved,
            readOnly: false, isNew: false, hasExistingDraft: true, serverTotal: null);
        reopened.SetOnline(current.Generation);
        reopened.ConfirmPostIntent = () => throw new InvalidOperationException("An unsaved server draft must not reach confirmation.");
        await reopened.PostCommand.ExecuteAsync(null);
        Assert.Equal("Thay đổi chỉ lưu cục bộ", reopened.Note);
        Assert.Contains("Lưu nháp máy chủ", reopened.Message);
        Assert.False(reopened.HasPending);
        Assert.Equal(0, transport.Writes);
        Assert.Null(await journal.ReadAsync(scope.Origin, default));
    }

    [AvaloniaFact]
    public async Task PostedSalesRowReadsAuthoritativeDetailEvenWithAnActiveStaleDraft()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-posted-row-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = new DraftScope(PendingOperation.CanonicalOrigin(current.Profile.Origin), current.Profile.Name,
            current.Identity.UserId);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var posted = PostableSale() with { Status = DocumentStatus.Posted, Version = PostedVersion, TotalCost = 11m };
        int details = 0;
        var reads = new CatalogReads
        {
            ReadSales = _ => Task.FromResult(new SalesPage(
                [Summary(posted.SaleId) with { Status = DocumentStatus.Posted }], null, null)),
            ReadSale = _ => { details++; return Task.FromResult(posted); },
        };
        using var workspace = new SalesWorkspaceViewModel(session, reads, new SalesDrafts(local), local, null!, null!);
        workspace.SetScope(scope, current.Generation);
        workspace.ActivateExisting = (_, id) => id == posted.SaleId;
        SalesEditorViewModel? opened = null;
        workspace.OpenRequested += editor => opened = editor;

        await workspace.SearchCommand.ExecuteAsync(null);
        workspace.SelectedSale = Assert.Single(workspace.Sales);
        await workspace.OpenSaleCommand.ExecuteAsync(null);

        Assert.Equal(1, details);
        using var readOnly = Assert.IsType<SalesEditorViewModel>(opened);
        Assert.True(readOnly.ReadOnly);
        Assert.Equal(11m, readOnly.ServerCost);
        Assert.False(readOnly.PostCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task SalesPostShowsServerStockRejectionAndKeepsTheAmbiguousIntent()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-post-stock-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = new DraftScope(PendingOperation.CanonicalOrigin(current.Profile.Origin), current.Profile.Name,
            current.Identity.UserId);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new SalesDrafts(local);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        var draft = PostableSale();
        var transport = new PostTransport(draft);
        transport.FirstResponse.SetException(new ClientApiException(ApiFailure.Application, httpStatus: 400,
            error: new ClientApiError("ValidationError", "", [new("SalesReceipt.InsufficientStock", "", null)], null)));
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        var reads = new CatalogReads { ReadSale = _ => Task.FromResult(draft) };
        using var editor = new SalesEditorViewModel(session, reads, null!,
            new SalesPostService(transport, coordinator), drafts, scope, "sales/stock-error",
            SalesEdit.FromServer(draft, CultureInfo.InvariantCulture), readOnly: false, isNew: false,
            hasExistingDraft: false, serverTotal: draft.TotalAmount);
        editor.SetOnline(current.Generation);
        editor.ConfirmPostIntent = () => Task.FromResult(true);

        await editor.PostCommand.ExecuteAsync(null);

        Assert.Contains("Tồn kho không đủ theo kết quả kiểm tra của máy chủ", editor.Message, StringComparison.Ordinal);
        Assert.Contains("SalesReceipt.InsufficientStock", editor.ValidationMessage, StringComparison.Ordinal);
        Assert.True(editor.HasPending);
        Assert.False(editor.IsPosted);
        Assert.True(editor.CheckCommand.CanExecute(null));
        Assert.False(editor.PostCommand.CanExecute(null));
        Assert.NotNull(await journal.ReadAsync(scope.Origin, default));
        Assert.Equal(1, transport.Writes);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SalesPostClearsTheStagedDraftAfterReserveFailureOnlyWhenTheJournalProvesItAbsent(bool readable)
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-post-reserve-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = new DraftScope(PendingOperation.CanonicalOrigin(current.Profile.Origin), current.Profile.Name,
            current.Identity.UserId);
        var drafts = new SalesDrafts(new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        var journal = new FailingPostReservation(readable);
        var draft = PostableSale();
        var transport = new PostTransport(draft);
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        var reads = new CatalogReads { ReadSale = _ => Task.FromResult(draft) };
        const string key = "sales/reserve-error";
        using var editor = new SalesEditorViewModel(session, reads, null!,
            new SalesPostService(transport, coordinator), drafts, scope, key,
            SalesEdit.FromServer(draft, CultureInfo.InvariantCulture), readOnly: false, isNew: false,
            hasExistingDraft: false, serverTotal: draft.TotalAmount);
        editor.SetOnline(current.Generation);
        editor.ConfirmPostIntent = () => Task.FromResult(true);

        await editor.PostCommand.ExecuteAsync(null);

        var stored = Assert.IsType<SalesEdit>(await drafts.ReadAsync(scope, key, default));
        Assert.Equal(!readable, editor.HasPending);
        Assert.Equal(!readable, stored.PendingIdentity is not null);
        Assert.Equal(readable, editor.PostCommand.CanExecute(null));
        Assert.Equal(0, transport.Writes);
        Assert.Contains("nhật ký ghi sổ", editor.Message, StringComparison.Ordinal);
    }

    private sealed class FailingPostReservation(bool readable) : IPendingOperationStore
    {
        private bool _attempted;

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) =>
            _attempted && !readable
                ? Task.FromException<PendingOperation?>(new IOException("Journal read failed."))
                : Task.FromResult<PendingOperation?>(null);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            _attempted = true;
            return Task.FromException<bool>(new IOException("Journal reserve failed."));
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Nothing can be settled.");
    }

    private static SaleDetail PostableSale() => new(42, "SA0000000042", new(2026, 12, 2), new(1, "Khách", true),
        new(1, "Kho", true), new(1, "Nhân viên", true), DocumentStatus.Draft, "Nháp máy chủ", null, Version,
        [new(6, 1, 2, "Hộp", 3m, 10m, false, 30m, null, null, "TEA - Trà", true)], 30m, null, null);

    private sealed class PostTransport(SaleDetail first) : ISalesPostApi, IOperationRecoveryApi, IOperationMutationApi,
        IOperationAdmissionPolicy
    {
        private readonly Guid _epoch = Guid.NewGuid();
        public SaleDetail Server { get; set; } = first;
        public TaskCompletionSource<PendingOperation> Dispatched { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<OperationEvidence?> FirstResponse { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public OperationEvidence? Outcome { get; set; }
        public int Writes { get; private set; }
        public int RecoveryReads { get; private set; }
        public string? OriginalVersion { get; private set; }

        public Task<SalesWriteContext> ReadSalesPostContextAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            Task.FromResult(new SalesWriteContext(new("web5-resolution-v1", _epoch, session.Identity.UserId, null, null),
                CanRead: true, CanWrite: false, CanPost: true));

        public Task<SalesWriteBaseline> ReadSalesPostBaselineAsync(SessionSnapshot session, long saleId,
            CancellationToken cancellationToken) => Task.FromResult(new SalesWriteBaseline(true, Server));

        public string FingerprintSalesPost(long saleId, string originalVersion) => new('a', 64);

        public WriteIntent PrepareSalesPost(SessionSnapshot session, Guid deploymentEpoch, long saleId,
            string originalVersion) => new(PendingOperation.CanonicalOrigin(session.Profile.Origin), "web5-resolution-v1",
                deploymentEpoch, session.Identity.UserId, FingerprintSalesPost(saleId, originalVersion), "Sales.Post", "POST",
                "/api/v1/sales-receipts/{saleId}/post", saleId, "{}"u8, originalVersion);

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
            CancellationToken cancellationToken) => Task.FromResult<SessionSnapshot?>(session);

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken cancellationToken)
        {
            Writes++;
            OriginalVersion = originalRowVersion;
            Dispatched.TrySetResult(pending);
            return FirstResponse.Task;
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            RecoveryReads++;
            return Task.FromResult(Outcome);
        }
    }
}
