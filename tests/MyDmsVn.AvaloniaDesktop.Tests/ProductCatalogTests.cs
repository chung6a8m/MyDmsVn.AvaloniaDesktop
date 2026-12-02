using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class ProductCatalogTests
{
    private static readonly Product Original = new(1, "COFFEE", "Cà phê", true, "kg", "AAAAAAAAAAE=");
    private static readonly Product Changed = Original with { Name = "Cà phê mới", RowVersion = "AAAAAAAAAAI=" };

    [AvaloniaFact]
    public async Task ViewUsesSearchPaginationDetailAndPermissionCommands()
    {
        var session = new ProductSession();
        var reads = new ProductReads();
        var catalog = new ProductCatalogStub
        {
            Availability = new(WriteCapabilityAssessment.MissingPermission, WriteCapabilityAssessment.Supported,
                WriteCapabilityAssessment.MissingCatalogConcurrency)
        };
        using var vm = new ProductsViewModel(session, reads, catalog);
        var view = new ProductsView { DataContext = vm };
        var window = new Window { Content = view, Width = 860, Height = 700 };
        window.Show();
        try
        {
            vm.SearchText = "  cà phê  ";
            vm.IncludeInactive = true;
            await Command(view, "SearchButton").ExecuteAsync(null);
            Assert.Equal(new CatalogQuery("cà phê", IncludeInactive: true), reads.Queries[0]);
            await Command(view, "NextPageButton").ExecuteAsync(null);
            Assert.Equal(reads.Queries[0] with { PageNumber = 2 }, reads.Queries[1]);

            await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
            Assert.False(view.FindControl<Button>("NewProductButton")!.IsEffectivelyEnabled);
            vm.SelectedProduct = Assert.Single(vm.Products);
            await Command(view, "OpenProductButton").ExecuteAsync(null);
            Assert.Equal([1], reads.DetailIds);
            Assert.Equal(Original.Name, view.FindControl<TextBox>("ProductNameInput")!.Text);
            Assert.False(view.FindControl<Button>("ChangeActiveButton")!.IsEffectivelyEnabled);
            vm.Name = "Cà phê rang";
            Assert.True(view.FindControl<Button>("SaveProductButton")!.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DuplicateSaveUsesOneOriginalSnapshotAndLeavesEditsOnConflict()
    {
        var session = new ProductSession();
        var reads = new ProductReads();
        var response = new TaskCompletionSource<ProductWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new ProductCatalogStub { Submit = response.Task };
        using var vm = new ProductsViewModel(session, reads, catalog);
        await OpenAsync(vm);
        vm.Name = "Nội dung đang sửa";
        var saved = vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        var submitted = Assert.Single(catalog.Intents);
        Assert.Equal(ProductWriteAction.Update, submitted.Action);
        Assert.Equal(Original.RowVersion, submitted.Original!.RowVersion);
        Assert.Equal("Nội dung đang sửa", submitted.Name);
        response.SetResult(new(new(RecoveryStatus.AdmissionRejected), [], Changed));
        await saved;

        Assert.Equal("Nội dung đang sửa", vm.Name);
        Assert.Equal("Nội dung đang sửa", vm.Submitted?.Name);
        Assert.Equal(Changed, vm.ConflictProduct);
        Assert.False(vm.SaveCommand.CanExecute(null));

        vm.BeginReeditCommand.Execute(null);
        Assert.Equal(Changed.Name, vm.Name);
        Assert.Equal("Nội dung đang sửa", vm.Submitted?.Name);
        Assert.Single(catalog.Intents);
        vm.Name = "Tên được chọn sau đối chiếu";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Changed.RowVersion, catalog.Intents[1].Original!.RowVersion);
        Assert.Equal("Tên được chọn sau đối chiếu", catalog.Intents[1].Name);
    }

    [AvaloniaFact]
    public async Task LateDetailAndListCannotPopulateNewActorEditor()
    {
        var session = new ProductSession();
        var reads = new ProductReads();
        using var vm = new ProductsViewModel(session, reads, new ProductCatalogStub());
        await vm.SearchCommand.ExecuteAsync(null);
        vm.SelectedProduct = Assert.Single(vm.Products);
        var lateDetail = new TaskCompletionSource<Product>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lateList = new TaskCompletionSource<ReadPage<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
        reads.Detail = lateDetail.Task;
        reads.Page = lateList.Task;
        var open = vm.OpenProductCommand.ExecuteAsync(null);
        var list = vm.SearchCommand.ExecuteAsync(null);
        session.SwitchActor();
        Assert.True(reads.DetailToken.IsCancellationRequested);
        Assert.True(reads.ListToken.IsCancellationRequested);

        lateDetail.SetResult(Original);
        lateList.SetResult(new([Original], 1, 25, 1));
        await Task.WhenAll(open, list);
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Products);
        Assert.Null(vm.SelectedProduct);
    }

    [AvaloniaFact]
    public async Task LateCommitCannotReadBackOrRevealPreviousActorsProduct()
    {
        var session = new ProductSession();
        var reads = new ProductReads();
        var response = new TaskCompletionSource<ProductWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new ProductCatalogStub { Submit = response.Task };
        using var vm = new ProductsViewModel(session, reads, catalog);
        await OpenAsync(vm);
        vm.Name = "Nội dung của tài khoản A";
        var saved = vm.SaveCommand.ExecuteAsync(null);
        session.SwitchActor();
        response.SetResult(new(new(RecoveryStatus.Committed, 1), []));
        await saved;

        Assert.Single(catalog.Intents);
        Assert.Equal([1], reads.DetailIds);
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        Assert.Empty(vm.RecoveryMessage);
        Assert.Null(vm.Submitted);
    }

    [AvaloniaFact]
    public async Task LookupDebouncesTypingAndDropsCancelledResponse()
    {
        var oldResult = new TaskCompletionSource<IReadOnlyList<CatalogLookup>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldStarted = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sought = new CatalogLookup(2, "TEA", "Trà", true);
        var reads = new ProductReads
        {
            Lookup = (query, token) =>
            {
                if (query.Search == "cà phê")
                {
                    oldStarted.SetResult(token);
                    return oldResult.Task;
                }
                return Task.FromResult<IReadOnlyList<CatalogLookup>>([sought]);
            }
        };
        using var vm = new ProductsViewModel(new ProductSession(), reads, new ProductCatalogStub(),
            TimeSpan.FromMilliseconds(30));
        vm.LookupText = "cà";
        vm.LookupText = "cà phê";
        var oldToken = await oldStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));

        var found = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(vm.LookupResults) && vm.LookupResults.Contains(sought))
                found.TrySetResult();
        };
        vm.LookupText = "trà";
        Assert.True(oldToken.IsCancellationRequested);
        await found.Task.WaitAsync(TimeSpan.FromSeconds(3));
        oldResult.SetResult([new(1, "COFFEE", "Cà phê", true)]);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Equal(sought, Assert.Single(vm.LookupResults));
        Assert.Equal([new LookupQuery("cà phê"), new LookupQuery("trà")], reads.Lookups);
    }

    [AvaloniaFact]
    public async Task CreateThenSetActiveReadsBackEachCommittedProduct()
    {
        var reads = new ProductReads();
        var created = Original with { Id = 3, Code = "NEW", Name = "Sản phẩm thử" };
        var stopped = created with { IsActive = false, RowVersion = Changed.RowVersion };
        var catalog = new ProductCatalogStub
        {
            SubmitHandler = edit =>
            {
                reads.Detail = Task.FromResult(edit.Action == ProductWriteAction.Create ? created : stopped);
                return Task.FromResult(new ProductWriteResult(new(RecoveryStatus.Committed, 3), []));
            }
        };
        using var vm = new ProductsViewModel(new ProductSession(), reads, catalog);
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        vm.NewProductCommand.Execute(null);
        vm.Code = "NEW";
        vm.Name = "Sản phẩm thử";
        vm.Unit = "kg";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal([3], reads.DetailIds);
        Assert.Equal(new ProductEdit(ProductWriteAction.Create, null, "NEW", "Sản phẩm thử", "kg", true),
            Assert.Single(catalog.Intents));

        await vm.ChangeActiveCommand.ExecuteAsync(null);
        Assert.Equal([3, 3], reads.DetailIds);
        Assert.Equal(new ProductEdit(ProductWriteAction.SetActive, created, "NEW", "Sản phẩm thử", "kg", false),
            catalog.Intents[1]);
        Assert.False(vm.IsActive);
    }

    [AvaloniaFact]
    public async Task LostCreateAcknowledgementReadsMatchingProductBackIntoSameEditor()
    {
        var reads = new ProductReads();
        var operationId = Guid.NewGuid();
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.PendingUnknown) { OperationId = operationId }, [])),
            Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Committed, 1) { OperationId = operationId })
        };
        using var vm = new ProductsViewModel(new ProductSession(), reads, catalog);
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        vm.NewProductCommand.Execute(null);
        vm.Code = "LOST-ACK";
        vm.Name = "Yêu cầu chưa nhận phản hồi";
        vm.Unit = "kg";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.CanEditFields);
        Assert.Equal(0, catalog.RecoveryChecks);
        Assert.Single(catalog.Intents);

        var committed = Changed with { Code = "LOST-ACK", Name = "Yêu cầu chưa nhận phản hồi" };
        reads.Detail = Task.FromResult(committed);
        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.Single(catalog.Intents);
        Assert.Equal(1, catalog.RecoveryChecks);
        Assert.Null(vm.RecoveredProduct);
        Assert.Equal([1], reads.DetailIds);
        Assert.Equal(committed.Name, vm.Name);
        Assert.False(vm.IsCreating);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.HasUnsavedChanges);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PriorFenceReleaseReenablesUnsentCreateButCannotReleaseAmbiguousSubmission(bool reserved)
    {
        var operationId = reserved ? Guid.NewGuid() : (Guid?)null;
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.PendingUnknown) { OperationId = operationId }, [])),
            Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Clear))
        };
        using var vm = new ProductsViewModel(new ProductSession(), new ProductReads(), catalog);
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        vm.NewProductCommand.Execute(null);
        vm.Code = "PRESERVE";
        vm.Name = "Giữ nội dung đang sửa";
        vm.Unit = "kg";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.SaveCommand.CanExecute(null));

        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.Equal("PRESERVE", vm.Code);
        Assert.Equal("Giữ nội dung đang sửa", vm.Name);
        Assert.Equal(!reserved, vm.SaveCommand.CanExecute(null));
        Assert.Single(catalog.Intents);
    }

    [AvaloniaFact]
    public async Task AnUnrelatedCommittedCreateDoesNotReplaceTheCurrentUnsentEditor()
    {
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.PendingUnknown), [])),
            Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Committed, 1) { OperationId = Guid.NewGuid() })
        };
        using var vm = new ProductsViewModel(new ProductSession(), new ProductReads(), catalog);
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        vm.NewProductCommand.Execute(null);
        vm.Code = "P-NEW";
        vm.Name = "Giữ thông tin sản phẩm mới";
        vm.Unit = "kg";
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.CheckRecoveryCommand.ExecuteAsync(null);

        Assert.True(vm.IsCreating);
        Assert.True(vm.CanEditFields);
        Assert.Equal("P-NEW", vm.Code);
        Assert.Equal("Giữ thông tin sản phẩm mới", vm.Name);
        Assert.Equal(Original, vm.RecoveredProduct);
        Assert.Single(catalog.Intents);
    }

    [AvaloniaFact]
    public async Task RevokedPermissionKeepsSubmittedValuesAndDisablesWriteCommands()
    {
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.AdmissionRejected),
                [new(null, nameof(WriteCapabilityAssessment.MissingPermission))]))
        };
        using var vm = new ProductsViewModel(new ProductSession(), new ProductReads(), catalog);
        await OpenAsync(vm);
        vm.Name = "Tên giữ lại";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Tên giữ lại", vm.Submitted?.Name);
        Assert.Equal("Tên giữ lại", vm.Name);
        Assert.Single(vm.ErrorMessages);
        Assert.True(vm.HasUnsavedChanges);
        Assert.False(vm.CanEditFields);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.ChangeActiveCommand.CanExecute(null));
        Assert.Single(catalog.Intents);
    }

    private static IAsyncRelayCommand Command(ProductsView view, string name) =>
        Assert.IsAssignableFrom<IAsyncRelayCommand>(view.FindControl<Button>(name)!.Command);

    private static async Task OpenAsync(ProductsViewModel vm)
    {
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.SearchCommand.ExecuteAsync(null);
        vm.SelectedProduct = Assert.Single(vm.Products);
        await vm.OpenProductCommand.ExecuteAsync(null);
    }

    private sealed partial class ProductSession : ISessionClient
    {
        public SessionSnapshot? Current { get; private set; } = Snapshot(1);
        public SessionFault? LastFault => null;
        public event Action? Changed;

        public void SwitchActor()
        {
            Current = Snapshot(2);
            Changed?.Invoke();
        }

        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (Current?.Generation != expected.Generation)
                return false;
            commit();
            return true;
        }

        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task LogoutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        private static SessionSnapshot Snapshot(int actor) => new(actor,
            ConnectionProfile.Create("Test", "https://example.test"), new(actor, "operator", "Operator"),
            new Dictionary<string, SessionCapabilities>());
    }

    private sealed class ProductCatalogStub : IProductCatalog
    {
        public ProductWriteAvailability Availability { get; init; } = new(WriteCapabilityAssessment.Supported,
            WriteCapabilityAssessment.Supported, WriteCapabilityAssessment.Supported);
        public Task<ProductWriteResult>? Submit { get; init; }
        public Func<ProductEdit, Task<ProductWriteResult>>? SubmitHandler { get; init; }
        public Task<RecoveryCheck>? Check { get; init; }
        public int RecoveryChecks { get; private set; }
        public List<ProductEdit> Intents { get; } = [];

        public Task<ProductWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult(Availability);

        public Task<ProductWriteResult> SubmitAsync(SessionSnapshot session, ProductEdit intent, CancellationToken ct,
            WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null)
        {
            Intents.Add(intent);
            return SubmitHandler?.Invoke(intent) ?? Submit ?? throw new NotSupportedException();
        }

        public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken ct,
            WriteSettlementHandoff? settlement = null)
        {
            RecoveryChecks++;
            return Check ?? throw new NotSupportedException();
        }

        public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed,
            CancellationToken ct, WriteSettlementHandoff? settlement = null) => throw new NotSupportedException();
    }

    private sealed class ProductReads : IReadApi
    {
        public List<CatalogQuery> Queries { get; } = [];
        public List<int> DetailIds { get; } = [];
        public List<LookupQuery> Lookups { get; } = [];
        public Func<LookupQuery, CancellationToken, Task<IReadOnlyList<CatalogLookup>>>? Lookup { get; init; }
        public Task<Product>? Detail { get; set; }
        public Task<ReadPage<Product>>? Page { get; set; }
        public CancellationToken DetailToken { get; private set; }
        public CancellationToken ListToken { get; private set; }

        public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            ListToken = cancellationToken;
            return Page ?? Task.FromResult(new ReadPage<Product>([Original], query.PageNumber, query.PageSize, 26));
        }

        public Task<Product> GetProductAsync(int id, CancellationToken cancellationToken)
        {
            DetailIds.Add(id);
            DetailToken = cancellationToken;
            return Detail ?? Task.FromResult(Original);
        }

        public Task<IReadOnlyList<CatalogLookup>> LookupAsync(CatalogKind kind, LookupQuery query, CancellationToken token)
        {
            Assert.Equal(CatalogKind.Products, kind);
            Lookups.Add(query);
            return Lookup?.Invoke(query, token) ?? throw new NotSupportedException();
        }
        public Task<ReadPage<Customer>> ListCustomersAsync(CatalogQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<Customer> GetCustomerAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<ReadPage<Warehouse>> ListWarehousesAsync(CatalogQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<Warehouse> GetWarehouseAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<ReadPage<Employee>> ListEmployeesAsync(CatalogQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<Employee> GetEmployeeAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<SalesPage> ListSalesAsync(SalesQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<SaleDetail> GetSaleAsync(long saleId, CancellationToken token) => throw new NotSupportedException();
        public Task<ReadPage<ReceiptDetail>> ListReceiptsAsync(ReceiptQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<ReceiptDetail> GetReceiptAsync(long receiptId, CancellationToken token) => throw new NotSupportedException();
        public Task<ReadPage<StockBalance>> ListBalancesAsync(BalanceQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<ReadPage<StockMovement>> ListStockCardAsync(StockCardQuery query, CancellationToken token) => throw new NotSupportedException();
    }
}
