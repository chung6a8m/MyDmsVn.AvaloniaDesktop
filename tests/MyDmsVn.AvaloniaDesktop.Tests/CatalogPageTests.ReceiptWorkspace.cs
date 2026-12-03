using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    [AvaloniaFact]
    public async Task ReceiptsUseOffsetPagingAndIgnoreLateSearchResults()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-receipts-page-"));
        var session = new CatalogSession();
        var store = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var late = new TaskCompletionSource<ReadPage<ReceiptDetail>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new List<ReceiptQuery>();
        var reads = new CatalogReads
        {
            ReadReceipts = query =>
            {
                queries.Add(query);
                return query.Search == "old" ? late.Task : Task.FromResult(new ReadPage<ReceiptDetail>(
                    [ReceiptFixture(query.PageNumber)], query.PageNumber, query.PageSize, 26));
            }
        };
        using var workspace = new ReceiptWorkspaceViewModel(session, reads, new ReceiptDrafts(store), store, null!);
        workspace.SetScope(ReceiptScope(session.Current!), session.Current!.Generation);
        workspace.Search = "old";
        var stale = workspace.SearchCommand.ExecuteAsync(null);
        workspace.Search = "new";
        await workspace.SearchCommand.ExecuteAsync(null);
        late.SetResult(new ReadPage<ReceiptDetail>([ReceiptFixture(7)], 1, 25, 1));
        await stale;
        Assert.Equal(1, Assert.Single(workspace.Receipts).ReceiptId);
        Assert.False(workspace.PreviousCommand.CanExecute(null));
        await workspace.NextCommand.ExecuteAsync(null);
        Assert.Equal(new ReceiptQuery(PageNumber: 2, Search: "new"), queries[^1]);
        Assert.Equal(2, Assert.Single(workspace.Receipts).ReceiptId);
        Assert.False(workspace.NextCommand.CanExecute(null));
        await workspace.PreviousCommand.ExecuteAsync(null);
        Assert.Equal(new ReceiptQuery(PageNumber: 1, Search: "new"), queries[^1]);
    }

    [AvaloniaFact]
    public async Task ReceiptTabRestoresRawOfflineChangesAndHidesThemFromAnotherActor()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-receipts-offline-"));
        var session = new CatalogSession();
        var reads = new CatalogReads();
        var store = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        using var connection = new ConnectionViewModel(session, reads);
        using var workspace = new ReceiptWorkspaceViewModel(session, reads, new ReceiptDrafts(store), store, null!);
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, store, receipts: workspace);
        window.Show();
        try
        {
            session.DisconnectSales(ApiFailure.Network);
            window.FindControl<Button>("ReceiptsButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("goods-receipts", window.Documents.Home.ActiveDockable?.Id);
            workspace.NewCommand.Execute(null);
            var tab = Assert.IsAssignableFrom<WorkspaceTab>(window.Documents.Home.ActiveDockable);
            var editor = Assert.IsType<ReceiptEditorViewModel>(tab.View.DataContext);
            editor.AddLine();
            editor.Note = "Giữ nguyên ghi chú khi mất kết nối.";
            var line = Assert.Single(editor.Lines);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.True(window.HasActiveDockPage);
            var grid = Assert.Single(tab.View.GetVisualDescendants().OfType<DataGrid>());
            grid.SelectedItem = line;
            grid.CurrentColumn = grid.Columns[3];
            grid.Focus();
            window.UpdateLayout();
            Assert.True(grid.BeginEdit());
            Dispatcher.UIThread.RunJobs();
            var box = Assert.IsAssignableFrom<TextBox>(window.FocusManager!.GetFocusedElement());
            box.SelectAll();
            window.KeyTextInput("12,");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("12,", line.Raw.UnitCost);
            Assert.False(editor.SubmitCommand.CanExecute(null));
            await editor.SaveDraftCommand.ExecuteAsync(null);
            Assert.False(editor.HasChanges);

            window.Documents.Factory.CloseDockable(tab);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(tab, window.Documents.Home.VisibleDockables!);
            await workspace.RefreshDraftsCommand.ExecuteAsync(null);
            workspace.SelectedDraft = Assert.Single(workspace.SavedDrafts);
            await workspace.OpenDraftCommand.ExecuteAsync(null);
            var reopened = Assert.IsAssignableFrom<WorkspaceTab>(window.Documents.Home.ActiveDockable);
            var restored = Assert.IsType<ReceiptEditorViewModel>(reopened.View.DataContext);
            Assert.Equal(line.Raw, Assert.Single(restored.Lines).Raw);
            Assert.Equal("12,", restored.Lines[0].Raw.UnitCost);
            Assert.Equal(editor.Note, restored.Note);
            Assert.False(restored.SubmitCommand.CanExecute(null));

            session.SwitchActor();
            Assert.DoesNotContain(reopened, window.Documents.Home.VisibleDockables!);
            await workspace.RefreshDraftsCommand.ExecuteAsync(null);
            Assert.Empty(workspace.SavedDrafts);
            session.ReturnToActor();
            Assert.Contains(reopened, window.Documents.Home.VisibleDockables!);
            Assert.Equal(new[] { "workspace", "settings" }, window.Documents.Capture(null).Tabs);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task ReceiptShowsDuplicateProductOnCurrentLineBeforeDispatch()
    {
        var session = new CatalogSession();
        var current = session.Current!;
        var baseline = ReceiptEdit.FromServer(ReceiptFixture(1), CultureInfo.InvariantCulture);
        var duplicate = baseline.Lines[0] with { ReceiptLineId = null, LineId = Guid.NewGuid() };
        using var editor = new ReceiptEditorViewModel(session, new CatalogReads(), null!, null!, ReceiptScope(current),
            "receipt:duplicate", baseline with { Lines = [baseline.Lines[0], duplicate] }, false, true);
        editor.SetOnline(current.Generation);
        Assert.True(editor.MoveLine(editor.Lines[0], 1));
        await editor.SubmitCommand.ExecuteAsync(null);
        Assert.Contains("Dòng 2 · Sản phẩm · Sản phẩm đã có trên phiếu", editor.ValidationMessage, StringComparison.Ordinal);
        Assert.False(editor.HasPending);
    }

    [AvaloniaFact]
    public async Task ReopenedReceiptRequiresExplicitAuthorizedServerReadAfterCertification()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-receipts-review-"));
        var session = new CatalogSession();
        var previous = session.Current!;
        var scope = ReceiptScope(previous);
        var server = ReceiptFixture(1);
        const string freshVersion = "AAAAAAAAAAM=";
        var reads = new CatalogReads { ReadReceipt = _ => Task.FromResult(server with { Version = freshVersion }) };
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new ReceiptDrafts(local);
        const string key = "receipt:needs-server-review";
        var marked = ReceiptEdit.FromServer(server, CultureInfo.InvariantCulture) with { NeedsServerReview = true };
        Assert.True(await drafts.TrySaveAsync(scope, key, null, marked, default));
        using var editor = new ReceiptEditorViewModel(session, reads, null!, drafts, scope, key,
            Assert.IsType<ReceiptEdit>(await drafts.ReadAsync(scope, key, default)), false, true);

        session.SwitchActor();
        editor.SetOnline(session.Current!.Generation);
        Assert.False(editor.IsOnline);
        Assert.False(editor.CanReload);
        session.ReturnToActor();
        editor.SetOnline(session.Current!.Generation);
        Assert.True(editor.IsOnline);
        Assert.True(editor.CanReload);
        Assert.False(editor.SubmitCommand.CanExecute(null));
        Assert.False(editor.PostCommand.CanExecute(null));
        Assert.Contains("Cần mở bản phiếu nhập máy chủ", editor.ServerState, StringComparison.Ordinal);

        await editor.ReloadServerAsync();
        Assert.True(editor.SubmitCommand.CanExecute(null));
        Assert.True(editor.PostCommand.CanExecute(null));
        var refreshed = Assert.IsType<ReceiptEdit>(await drafts.ReadAsync(scope, key, default));
        Assert.False(refreshed.NeedsServerReview);
        Assert.Equal(freshVersion, refreshed.OriginalVersion);
    }

    [AvaloniaFact]
    public async Task ReceiptPostRequiresConfirmationAndRecoversOnceFromTheReopenedDraft()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-receipts-post-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var scope = ReceiptScope(current);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new ReceiptDrafts(local);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        var server = ReceiptFixture(42);
        var reads = new CatalogReads { ReadReceipt = _ => Task.FromResult(server) };
        var transport = new ReceiptPostTransport(server);
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        var service = new ReceiptWriteService(transport, coordinator, new SqliteReceiptDraftWriteStore(journal, local));
        const string key = "receipt:post-test";
        using var editor = new ReceiptEditorViewModel(session, reads, service, drafts, scope, key,
            ReceiptEdit.FromServer(server, CultureInfo.InvariantCulture), false, false);
        editor.SetOnline(current.Generation);
        var view = new ReceiptEditorView(editor);
        var window = new Window { Content = view, Width = 1000, Height = 650 };
        window.Show();
        try
        {
            var button = view.FindControl<Button>("PostButton")!;
            Assert.True(button.IsEnabled);
            var canceled = editor.PostCommand.ExecuteAsync(null);
            Answer("KeepEditing");
            await canceled;
            Assert.Equal(0, transport.Writes);

            var posting = editor.PostCommand.ExecuteAsync(null);
            Answer("DiscardEdits");
            var identity = await transport.Dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(identity, await journal.ReadAsync(scope.Origin, default));
            Assert.Equal(identity, (await drafts.ReadAsync(scope, key, default))!.PendingIdentity);
            Assert.False(editor.PostCommand.CanExecute(null));
            await editor.PostCommand.ExecuteAsync(null);

            transport.Response.SetResult(null);
            await posting;
            Assert.True(editor.HasPending);
            Assert.Contains(identity.OperationId.ToString("D"), editor.ServerState, StringComparison.Ordinal);
            Assert.False(editor.CanEdit);

            var restartedLocal = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
            var restartedDrafts = new ReceiptDrafts(restartedLocal);
            var restartedJournal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
            var restartedCoordinator = new WriteRecoveryCoordinator(session, restartedJournal, transport, transport, transport);
            var restartedService = new ReceiptWriteService(transport, restartedCoordinator,
                new SqliteReceiptDraftWriteStore(restartedJournal, restartedLocal));
            var staged = Assert.IsType<ReceiptEdit>(await restartedDrafts.ReadAsync(scope, key, default));
            using var reopened = new ReceiptEditorViewModel(session, reads, restartedService, restartedDrafts, scope, key,
                staged, false, true);
            reopened.SetOnline(current.Generation);
            Assert.True(reopened.CheckCommand.CanExecute(null));
            Assert.False(reopened.CanEdit);
            transport.Outcome = new OperationEvidence(identity, OperationOutcomeState.Committed, server.ReceiptId)
            {
                ReceiptPost = new(server.ReceiptId, new DateTimeOffset(2026, 12, 3, 2, 0, 0, TimeSpan.Zero))
            };
            await reopened.CheckCommand.ExecuteAsync(null);

            Assert.True(reopened.IsPosted);
            Assert.False(reopened.HasPending);
            Assert.False(reopened.CanEdit);
            Assert.False(reopened.PostCommand.CanExecute(null));
            Assert.Equal(1, transport.Writes);
            Assert.Null(await restartedJournal.ReadAsync(scope.Origin, default));
            var settled = Assert.IsType<ReceiptEdit>(await restartedDrafts.ReadAsync(scope, key, default));
            Assert.True(settled.IsPosted);
            Assert.Null(settled.PendingIdentity);
            Assert.Equal("2026-12-03T02:00:00.0000000Z", settled.PostedAtUtc);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray())
                dialog.Close();
            window.Close();
        }

        void Answer(string name)
        {
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Ghi sổ phiếu nhập", dialog.Title);
            dialog.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    private static ReceiptDetail ReceiptFixture(long id) =>
        new(id, $"GR{id:D10}", new(2026, 12, 3), new(1, "W1 - Kho", true), new(2, "E2 - Nhân viên", true),
            DocumentStatus.Draft, "Nháp máy chủ", null, Version, [new(8, 1, 3, 1.2345m, 2.75m, "TEA - Trà", true)]);

    private static DraftScope ReceiptScope(SessionSnapshot session) =>
        new(PendingOperation.CanonicalOrigin(session.Profile.Origin), session.Profile.Name, session.Identity.UserId);

    private sealed class ReceiptPostTransport(ReceiptDetail server)
        : IReceiptWriteApi, IOperationRecoveryApi, IOperationMutationApi, IOperationAdmissionPolicy
    {
        private readonly Guid _epoch = Guid.NewGuid();
        public TaskCompletionSource<PendingOperation> Dispatched { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<OperationEvidence?> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public OperationEvidence? Outcome { get; set; }
        public int Writes { get; private set; }

        public Task<ReceiptWriteContext> ReadReceiptWriteContextAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            Task.FromResult(new ReceiptWriteContext(new("web5-resolution-v1", _epoch, session.Identity.UserId, null, null),
                CanRead: true, CanWrite: true, CanPost: true));

        public Task<ReceiptWriteBaseline> ReadReceiptWriteBaselineAsync(SessionSnapshot session, long? receiptId,
            bool posting, CancellationToken cancellationToken)
        {
            Assert.Equal(server.ReceiptId, receiptId);
            Assert.True(posting);
            return Task.FromResult(new ReceiptWriteBaseline(true, server));
        }

        public string FingerprintReceiptPost(long receiptId, string originalVersion) => new('b', 64);
        public string FingerprintReceiptWrite(ReceiptSubmission submission) => throw new NotSupportedException();
        public WriteIntent PrepareReceiptWrite(SessionSnapshot session, Guid deploymentEpoch, ReceiptSubmission submission) =>
            throw new NotSupportedException();

        public WriteIntent PrepareReceiptPost(SessionSnapshot session, Guid deploymentEpoch, long receiptId, string originalVersion) =>
            new(PendingOperation.CanonicalOrigin(session.Profile.Origin), "web5-resolution-v1", deploymentEpoch,
                session.Identity.UserId, FingerprintReceiptPost(receiptId, originalVersion), "Receipt.Post", "POST",
                "/api/v1/goods-receipts/{receiptId}/post", receiptId, "{}"u8, originalVersion);

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
            CancellationToken cancellationToken) => Task.FromResult<SessionSnapshot?>(session);

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken cancellationToken)
        {
            Assert.Equal(server.Version, originalRowVersion);
            Writes++;
            Dispatched.TrySetResult(pending);
            return Response.Task;
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken) => Task.FromResult(Outcome);
    }
}
