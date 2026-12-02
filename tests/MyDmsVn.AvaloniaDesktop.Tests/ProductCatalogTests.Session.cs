using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class ProductCatalogTests
{
    [AvaloniaFact]
    public async Task ExpiredEditorResumesOnlyForOriginalProfileAndActorWithOriginalVersion()
    {
        var session = new ProductSession();
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.AdmissionRejected), []))
        };
        using var vm = new ProductsViewModel(session, new ProductReads(), catalog);
        await OpenAsync(vm);
        vm.Name = "Tên sản phẩm chưa lưu";

        session.SetCurrent(null);
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(2, actor: 2));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(3, actor: 1, profileName: "Khác"));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(4, actor: 1));

        Assert.True(vm.HasUnsavedChanges);
        Assert.Equal("Tên sản phẩm chưa lưu", vm.Name);
        Assert.False(vm.SaveCommand.CanExecute(null));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Original, Assert.Single(catalog.Intents).Original);
    }

    [AvaloniaFact]
    public async Task ExpiryDuringSubmitKeepsInputButNeverReenablesSavingTheUnknownIntent()
    {
        var session = new ProductSession();
        var response = new TaskCompletionSource<ProductWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new ProductCatalogStub
        {
            Submit = response.Task,
            Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Clear))
        };
        using var vm = new ProductsViewModel(session, new ProductReads(), catalog);
        await OpenAsync(vm);
        vm.Name = "Yêu cầu chưa có phản hồi";
        var save = vm.SaveCommand.ExecuteAsync(null);

        session.SetCurrent(null);
        response.SetResult(new(new(RecoveryStatus.PendingUnknown), []));
        await save;
        session.SetCurrent(ProductSession.For(2, actor: 1));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.CheckRecoveryCommand.ExecuteAsync(null);

        Assert.Equal("Yêu cầu chưa có phản hồi", vm.Name);
        Assert.False(vm.CanEditFields);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.Single(catalog.Intents);
    }

    [AvaloniaFact]
    public async Task DiscardAfterSessionExpiresRemovesOnlyTheConfirmedSnapshotsEditor()
    {
        var session = new ProductSession();
        using var vm = new ProductsViewModel(session, new ProductReads(), new ProductCatalogStub());
        await OpenAsync(vm);
        vm.Name = "Bản đang sửa của tài khoản trước";
        var originalSession = session.Current!;
        session.SetCurrent(null);
        Assert.True(vm.HasRetainedUnsavedChanges);

        session.SetCurrent(ProductSession.For(2, actor: 2));
        await OpenAsync(vm);
        vm.Name = "Bản đang sửa của tài khoản mới";
        vm.DiscardCurrentEditor(originalSession);

        Assert.False(vm.HasRetainedUnsavedChanges);
        Assert.Equal("Bản đang sửa của tài khoản mới", vm.Name);
        session.SetCurrent(ProductSession.For(3, actor: 1));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmedRecoveryShowsReadbackRetryAfterDetailFailure(bool expiresDuringRead)
    {
        var session = new ProductSession();
        var failedRead = new TaskCompletionSource<Product>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = new ProductReads { Detail = failedRead.Task };
        var catalog = new ProductCatalogStub { Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Committed, 1)) };
        using var vm = new ProductsViewModel(session, reads, catalog);
        var view = new ProductsView { DataContext = vm };
        var window = new Window { Content = view, Width = 860, Height = 700 };
        window.Show();
        try
        {
            var retry = Assert.IsType<Button>(view.FindControl<Button>("RetryRecoveryReadbackButton"));
            Assert.False(retry.IsVisible);
            var recovery = vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal([1], reads.DetailIds);
            if (expiresDuringRead)
                session.SetCurrent(null);
            failedRead.SetException(new ClientApiException(expiresDuringRead ? ApiFailure.NoSession : ApiFailure.Forbidden));
            await recovery;

            if (expiresDuringRead)
            {
                session.SetCurrent(ProductSession.For(2, actor: 2));
                Assert.False(retry.IsVisible);
                session.SetCurrent(ProductSession.For(3, actor: 1));
            }
            Assert.False(vm.HasEditor);
            Assert.True(retry.IsVisible);
            Assert.True(retry.IsEffectivelyEnabled);

            reads.Detail = Task.FromResult(Changed);
            await Command(view, "RetryRecoveryReadbackButton").ExecuteAsync(null);
            Assert.Equal(Changed, vm.RecoveredProduct);
            Assert.False(retry.IsVisible);
            Assert.Equal([1, 1], reads.DetailIds);
            Assert.Equal(1, catalog.RecoveryChecks);
            Assert.Empty(catalog.Intents);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ReservedCreateRecoversIntoOriginalEditorAfterReauthentication()
    {
        var session = new ProductSession();
        var backend = new InterruptedProductWrite();
        var reads = new ProductReads();
        using var vm = new ProductsViewModel(session, reads, backend.Catalog(session));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        vm.NewProductCommand.Execute(null);
        vm.Code = "NEW";
        vm.Name = "Sản phẩm mới";
        vm.Unit = "kg";

        var save = vm.SaveCommand.ExecuteAsync(null);
        var reserved = await backend.Dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
        backend.Outcome = new(reserved, OperationOutcomeState.Committed, 21);
        reads.Detail = Task.FromResult(Changed with { Id = 21, Code = "NEW", Name = "Sản phẩm mới" });

        session.SetCurrent(ProductSession.For(2, actor: 2));
        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.False(vm.HasEditor);
        Assert.Null(vm.RecoveredProduct);
        Assert.Empty(reads.DetailIds);
        Assert.Empty(backend.RecoveryActors);
        Assert.Equal(reserved, backend.Pending);

        session.SetCurrent(ProductSession.For(3, actor: 1));
        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.True(vm.HasEditor);
        Assert.False(vm.IsCreating);
        Assert.False(vm.HasUnsavedChanges);
        Assert.Null(vm.RecoveredProduct);
        Assert.Equal([21], reads.DetailIds);
        Assert.Equal([1], backend.RecoveryActors);
        Assert.Null(backend.Pending);
        backend.FirstResponse.SetResult(null);
        await save;
        Assert.Single(backend.Dispatches);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReservedUpdateCanReviewFreshBaselineAfterCertifiedNonExecutionAndReauthentication(
        bool pauseAfterJournalCommit)
    {
        var session = new ProductSession();
        var backend = new InterruptedProductWrite { PauseAfterJournalCommit = pauseAfterJournalCommit };
        var reads = new ProductReads();
        using var vm = new ProductsViewModel(session, reads, backend.Catalog(session));
        await OpenAsync(vm);
        vm.Name = "Nội dung từ yêu cầu trước";
        var save = vm.SaveCommand.ExecuteAsync(null);
        var reserved = await (pauseAfterJournalCommit ? backend.JournalReserved.Task : backend.Dispatched.Task)
            .WaitAsync(TimeSpan.FromSeconds(5));
        backend.Outcome = new(reserved, OperationOutcomeState.CertifiedNotExecuted, Certificate: new(
            "7104edf2-7c79-4a77-a9af-bea059957ecb", $"rv-conflict-{reserved.OperationId:D}",
            "2026-12-02T08:10:00.0000000Z", "Catalog.ConcurrencyConflict"));
        backend.Baseline = Changed;
        reads.Detail = Task.FromResult(Changed);

        session.SetCurrent(null);
        session.SetCurrent(ProductSession.For(2, actor: 1));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.True(vm.ShowConfirm);
        Assert.False(vm.SaveCommand.CanExecute(null));
        await vm.ConfirmRecoveryCommand.ExecuteAsync(null);
        Assert.Null(backend.Pending);
        Assert.Equal("Nội dung từ yêu cầu trước", vm.Name);
        Assert.False(vm.SaveCommand.CanExecute(null));

        await vm.LoadConflictCommand.ExecuteAsync(null);
        Assert.True(vm.BeginReeditCommand.CanExecute(null));
        vm.BeginReeditCommand.Execute(null);
        Assert.Equal(Changed.Name, vm.Name);
        Assert.Equal("Nội dung từ yêu cầu trước", vm.Submitted!.Name);
        int priorDispatches = pauseAfterJournalCommit ? 0 : 1;
        Assert.Equal(priorDispatches, backend.Dispatches.Count);

        backend.ReserveResponse.TrySetResult(true);
        backend.FirstResponse.TrySetResult(null);
        await save;
        Assert.Equal(priorDispatches, backend.Dispatches.Count);
        vm.Name = "Nội dung được duyệt sau đối chiếu";
        Assert.True(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(priorDispatches + 1, backend.Dispatches.Count);
        Assert.NotEqual(reserved.OperationId, backend.Dispatches[^1].OperationId);
        Assert.Equal(Changed.RowVersion, backend.PreparedEdits[^1].Original!.RowVersion);
    }

    private sealed class InterruptedProductWrite : IProductWriteApi, IPendingOperationStore,
        IOperationRecoveryApi, IOperationMutationApi, IOperationAdmissionPolicy
    {
        private readonly Guid _epoch = Guid.NewGuid();
        private PendingOperation? _firstReservation;
        public bool PauseAfterJournalCommit { get; init; }
        public bool PauseAfterSettlement { get; set; }
        public bool DenyRecovery { get; set; }
        public TaskCompletionSource Settled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ResumeSettlement { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Product Baseline { get; set; } = Original;
        public PendingOperation? Pending { get; private set; }
        public OperationEvidence? Outcome { get; set; }
        public TaskCompletionSource<PendingOperation> JournalReserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> ReserveResponse { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<PendingOperation> Dispatched { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<OperationEvidence?> FirstResponse { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<PendingOperation> Dispatches { get; } = [];
        public List<ProductEdit> PreparedEdits { get; } = [];
        public List<int> RecoveryActors { get; } = [];

        public ProductCatalog Catalog(ProductSession session) =>
            new(this, new WriteRecoveryCoordinator(session, this, this, this, this));

        public Task<ProductWriteContext> ReadProductWriteContextAsync(SessionSnapshot session, CancellationToken token) =>
            Task.FromResult(new ProductWriteContext(new("master-write-v1", _epoch, session.Identity.UserId,
                new HashSet<string> { "Catalog.products.Create", "Catalog.products.Update" }, "catalog-rowversion-v1"), true, true));

        public Task<ProductWriteBaseline> ReadProductWriteBaselineAsync(SessionSnapshot session, int? id,
            CancellationToken token) => Task.FromResult(new ProductWriteBaseline(true, id.HasValue ? Baseline : null));

        public WriteIntent PrepareProductWrite(SessionSnapshot session, Guid epoch, ProductEdit edit)
        {
            PreparedEdits.Add(edit);
            var origin = PendingOperation.CanonicalOrigin(session.Profile.Origin);
            return edit.Original is { } original
                ? new(origin, "master-write-v1", epoch, session.Identity.UserId, new string('a', 64),
                    "Catalog.products.Update", "PUT", "/api/v1/catalog/products/{id}", original.Id, "{}"u8, original.RowVersion)
                : new(origin, "master-write-v1", epoch, session.Identity.UserId, new string('b', 64),
                    "Catalog.products.Create", "POST", "/api/v1/catalog/products", null, "{}"u8, null);
        }

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken token) => Task.FromResult(Pending);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken token)
        {
            if (Pending is not null)
                return Task.FromResult(false);
            Pending = pending;
            if (_firstReservation is not null)
                return Task.FromResult(true);
            _firstReservation = pending;
            JournalReserved.SetResult(pending);
            return PauseAfterJournalCommit ? ReserveResponse.Task : Task.FromResult(true);
        }

        public async Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commit, CancellationToken token)
        {
            if (Pending != expected || !commit(() => Pending = null))
                return false;
            if (PauseAfterSettlement)
            {
                Settled.SetResult();
                await ResumeSettlement.Task;
            }
            return true;
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending, CancellationToken token)
        {
            RecoveryActors.Add(session.Identity.UserId);
            if (DenyRecovery)
                throw new ClientApiException(ApiFailure.Forbidden);
            return Task.FromResult(Outcome);
        }

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> body, string? rowVersion, CancellationToken token)
        {
            Assert.Equal(pending, Pending);
            Dispatches.Add(pending);
            if (pending == _firstReservation)
            {
                Dispatched.SetResult(pending);
                return FirstResponse.Task;
            }
            return Task.FromResult<OperationEvidence?>(new(pending, OperationOutcomeState.Committed, pending.TargetId ?? 23));
        }

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool granted,
            CancellationToken token) => Task.FromResult<SessionSnapshot?>(session);
    }

    private sealed partial class ProductSession
    {
        public void SetCurrent(SessionSnapshot? snapshot)
        {
            Current = snapshot;
            Changed?.Invoke();
        }

        public static SessionSnapshot For(long generation, int actor, string profileName = "Test") =>
            Snapshot(actor) with
            {
                Generation = generation,
                Profile = ConnectionProfile.Create(profileName, "https://example.test")
            };
    }
}
