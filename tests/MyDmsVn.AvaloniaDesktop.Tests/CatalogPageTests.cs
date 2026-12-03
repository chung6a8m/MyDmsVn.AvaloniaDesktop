using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Features.Catalog;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    private const string Version = "AAAAAAAAAAE=";
    private static readonly Customer Customer = new(3, "C3", "Khách hàng", true, "", "0123", null, Version);
    private static readonly Warehouse Warehouse = new(3, "W3", "Kho", false, "Kho A", Version);
    private static readonly Employee Employee = new(3, "E3", "Nhân viên", true, "0456", 7, Version);

    [AvaloniaTheory]
    [InlineData(CatalogKind.Customers, true, true, false)]
    [InlineData(CatalogKind.Warehouses, true, false, false)]
    [InlineData(CatalogKind.Employees, false, false, true)]
    public async Task TabsBindTypedFieldsAndRouteUpdateUsingOriginalVersion(CatalogKind kind, bool address, bool taxCode, bool userId)
    {
        var reads = new CatalogReads();
        var maintenance = new Maintenance();
        using var vm = new CatalogWorkspaceViewModel(new CatalogSession(), reads, maintenance);
        var page = Assert.Single(vm.Pages, candidate => candidate.Kind == kind);
        var view = new CatalogWorkspaceView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        try
        {
            vm.SelectedPage = page;
            await page.RefreshAvailabilityCommand.ExecuteAsync(null);
            page.Search = "  Mã  ";
            page.IncludeInactive = true;
            await page.SearchCommand.ExecuteAsync(null);
            Assert.Equal((kind, new CatalogQuery("Mã", IncludeInactive: true)), reads.LastQuery);
            page.SelectedRow = Assert.Single(page.Rows);
            await page.OpenCommand.ExecuteAsync(null);
            var tabs = Assert.IsType<TabControl>(view.Content);
            Assert.Same(page, tabs.SelectedItem);
            var entryView = Assert.Single(tabs.GetVisualDescendants().OfType<CatalogPageView>());
            Assert.Equal(address, entryView.FindControl<StackPanel>("AddressField")!.IsVisible);
            Assert.Equal(taxCode, entryView.FindControl<StackPanel>("TaxCodeField")!.IsVisible);
            Assert.Equal(userId, entryView.FindControl<StackPanel>("UserIdField")!.IsVisible);
            Assert.Equal(page.Name, entryView.FindControl<TextBox>("NameInput")!.Text);
            page.Name = "Tên vừa sửa";
            var save = Assert.IsAssignableFrom<IAsyncRelayCommand>(entryView.FindControl<Button>("SaveButton")!.Command);
            Assert.True(save.CanExecute(null));
            await save.ExecuteAsync(null);
            var edit = Assert.Single(maintenance.Intents);
            Assert.Equal(kind, edit.Kind);
            Assert.Equal(Version, edit.Original!.RowVersion);
            Assert.Equal("Tên vừa sửa", edit.Name);
            if (edit is CustomerEdit customerEdit)
                Assert.Equal("", customerEdit.Address);
            if (edit is EmployeeEdit employeeEdit)
                Assert.Equal(7, employeeEdit.UserId);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ConflictPreservesSubmittedSnapshotAndMakesReeditExplicit()
    {
        var concurrent = Warehouse with { Name = "Máy chủ", RowVersion = "AAAAAAAAAAI=" };
        var maintenance = new Maintenance
        {
            OnSubmit = _ => new(new(RecoveryStatus.AdmissionRejected), [new(null, "Catalog.ConcurrencyConflict")], concurrent)
        };
        using var page = new CatalogPageViewModel(CatalogKind.Warehouses, new CatalogSession(), new CatalogReads(), maintenance);
        await OpenAsync(page);
        page.Name = "Nội dung mình nhập";
        await page.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Nội dung mình nhập", page.Name);
        Assert.Equal("Nội dung mình nhập", page.Submitted?.Name);
        Assert.False(page.SaveCommand.CanExecute(null));
        Assert.Equal(concurrent, page.CurrentServerRow);
        page.BeginReeditCommand.Execute(null);
        Assert.Equal(concurrent.Name, page.Name);
        Assert.Single(maintenance.Intents);
        Assert.False(page.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task SavedReferenceKeepsInactiveAndMissingIdsAndDropsPriorActorResponse()
    {
        var session = new CatalogSession();
        var reads = new CatalogReads();
        using var page = new CatalogPageViewModel(CatalogKind.Warehouses, session, reads, new Maintenance());
        page.ReferenceId = "3";
        await page.ResolveReferenceCommand.ExecuteAsync(null);
        Assert.Contains("Ngừng sử dụng · ID 3", page.ReferenceMessage);
        page.ReferenceId = "13";
        await page.ResolveReferenceCommand.ExecuteAsync(null);
        Assert.Contains("Không tìm thấy ID 13", page.ReferenceMessage);
        Assert.Equal("13", page.ReferenceId);

        var pending = new TaskCompletionSource<Warehouse>(TaskCreationOptions.RunContinuationsAsynchronously);
        reads.WarehouseDetail = pending.Task;
        page.ReferenceId = "3";
        var reading = page.ResolveReferenceCommand.ExecuteAsync(null);
        session.SwitchActor();
        pending.SetResult(Warehouse);
        await reading;
        Assert.Null(page.ReferenceId);
        Assert.Empty(page.ReferenceMessage);
    }

    [AvaloniaFact]
    public async Task ChangedPermissionKeepsEditsAndDisablesWriteCommands()
    {
        var maintenance = new Maintenance
        {
            OnSubmit = _ => new(new(RecoveryStatus.AdmissionRejected), [new(null, "MissingPermission")])
        };
        using var page = new CatalogPageViewModel(CatalogKind.Employees, new CatalogSession(), new CatalogReads(), maintenance);
        await OpenAsync(page);
        page.Name = "Tên mới";
        await page.SaveCommand.ExecuteAsync(null);
        Assert.False(page.SaveCommand.CanExecute(null));
        Assert.False(page.CanEdit);
        Assert.Equal("Tên mới", page.Name);
        Assert.Equal(7, Assert.IsType<EmployeeEdit>(page.Submitted).UserId);
        Assert.Single(maintenance.Intents);
    }

    [AvaloniaFact]
    public async Task PendingEditorRestoresForItsActorAndRequiresMatchingSettlement()
    {
        var id = Guid.NewGuid();
        var session = new CatalogSession();
        var maintenance = new Maintenance
        {
            OnSubmit = _ => new(new(RecoveryStatus.PendingUnknown) { OperationId = id }, [])
        };
        using var page = new CatalogPageViewModel(CatalogKind.Warehouses, session, new CatalogReads(), maintenance);
        await OpenAsync(page);
        await page.ToggleCommand.ExecuteAsync(null);
        Assert.False(page.HasUnsavedChanges);
        Assert.Equal(CatalogWriteAction.SetActive, page.Submitted?.Action);

        session.SwitchActor();
        Assert.False(page.HasEditor);
        Assert.Null(page.Submitted);
        session.ReturnToActor();
        await page.RefreshAvailabilityCommand.ExecuteAsync(null);
        Assert.Equal(CatalogWriteAction.SetActive, page.Submitted?.Action);
        Assert.False(page.ToggleCommand.CanExecute(null));

        maintenance.Recovery = new(RecoveryStatus.Committed, Warehouse.Id) { OperationId = Guid.NewGuid() };
        await page.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.True(page.HasEditor);
        Assert.False(page.ToggleCommand.CanExecute(null));

        maintenance.Recovery = new(RecoveryStatus.Committed, Warehouse.Id) { OperationId = id };
        await page.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.False(page.HasEditor);
        Assert.Equal(Warehouse, page.RecoveredRow);
        Assert.Single(maintenance.Intents);
    }

    [AvaloniaFact]
    public async Task LaterCommitPreservesEarlierUnreadResultAcrossActorChange()
    {
        var later = Warehouse with { Id = 4, Code = "W4" };
        var reads = new CatalogReads
        {
            ReadWarehouse = id => id == Warehouse.Id
                ? Task.FromException<Warehouse>(new ClientApiException(ApiFailure.Timeout))
                : Task.FromResult(later)
        };
        var session = new CatalogSession();
        var maintenance = new Maintenance
        {
            OnSubmit = edit => new(new(RecoveryStatus.Committed, edit.Code == Warehouse.Code ? Warehouse.Id : later.Id)
                { OperationId = Guid.NewGuid() }, [])
        };
        using var page = new CatalogPageViewModel(CatalogKind.Warehouses, session, reads, maintenance);
        await page.RefreshAvailabilityCommand.ExecuteAsync(null);

        await CreateAsync(Warehouse);
        Assert.True(page.RetryReadBackCommand.CanExecute(null));
        await CreateAsync(later);
        Assert.Equal(later, page.RecoveredRow);
        Assert.True(page.RetryReadBackCommand.CanExecute(null));

        session.SwitchActor();
        Assert.False(page.RetryReadBackCommand.CanExecute(null));
        session.ReturnToActor();
        reads.ReadWarehouse = id =>
        {
            Assert.Equal(Warehouse.Id, id);
            return Task.FromResult(Warehouse);
        };
        await page.RetryReadBackCommand.ExecuteAsync(null);
        Assert.Equal(Warehouse, page.RecoveredRow);
        Assert.False(page.RetryReadBackCommand.CanExecute(null));
        Assert.Equal(2, maintenance.Intents.Count);

        async Task CreateAsync(Warehouse row)
        {
            Assert.True(page.NewEntryCommand.CanExecute(null));
            page.NewEntryCommand.Execute(null);
            page.Code = row.Code;
            page.Name = row.Name;
            await page.SaveCommand.ExecuteAsync(null);
        }
    }

    [AvaloniaFact]
    public async Task PersistentReadbackFailureLeavesLaterUnreadResultReachable()
    {
        var readerReady = false;
        var later = Warehouse with { Id = 4, Code = "W4" };
        var reads = new CatalogReads
        {
            ReadWarehouse = id => readerReady && id == later.Id
                ? Task.FromResult(later)
                : Task.FromException<Warehouse>(new ClientApiException(ApiFailure.Forbidden))
        };
        var maintenance = new Maintenance();
        using var page = new CatalogPageViewModel(CatalogKind.Warehouses, new CatalogSession(), reads, maintenance);
        maintenance.Recovery = new(RecoveryStatus.Committed, Warehouse.Id) { OperationId = Guid.NewGuid() };
        await page.CheckRecoveryCommand.ExecuteAsync(null);
        maintenance.Recovery = new(RecoveryStatus.Committed, later.Id) { OperationId = Guid.NewGuid() };
        await page.CheckRecoveryCommand.ExecuteAsync(null);

        readerReady = true;
        await page.RetryReadBackCommand.ExecuteAsync(null);
        await page.RetryReadBackCommand.ExecuteAsync(null);
        Assert.Equal(later, page.RecoveredRow);
        Assert.True(page.RetryReadBackCommand.CanExecute(null));
        Assert.Contains(Warehouse.Id.ToString(), page.RetryReadbackLabel);
        Assert.Empty(maintenance.Intents);
    }

    private static async Task OpenAsync(CatalogPageViewModel page)
    {
        await page.RefreshAvailabilityCommand.ExecuteAsync(null);
        await page.SearchCommand.ExecuteAsync(null);
        page.SelectedRow = Assert.Single(page.Rows);
        await page.OpenCommand.ExecuteAsync(null);
    }

    private sealed class CatalogSession : ISessionClient
    {
        public SessionSnapshot? Current { get; private set; } = Snapshot(1);
        public SessionFault? LastFault { get; private set; }

        public void DisconnectSales(ApiFailure failure)
        {
            LastFault = new SessionFault(Current!.Generation, failure);
            Current = null;
            Changed?.Invoke();
        }
        public event Action? Changed;

        public void SetDocumentRead(string feature, bool canRead)
        {
            Current = Current! with
            {
                Capabilities = new Dictionary<string, SessionCapabilities> { [feature] = new(canRead, false, false) }
            };
            Changed?.Invoke();
        }


        public void ChangeInventoryCapability(bool canRead)
        {
            Current = Current! with
            {
                Capabilities = new Dictionary<string, SessionCapabilities>
                {
                    ["inventory-balances"] = new(canRead, false, false),
                },
            };
            Changed?.Invoke();
        }

        public void SwitchActor()
        {
            Current = Snapshot(2);
            Changed?.Invoke();
        }

        public void ReturnToActor()
        {
            Current = Snapshot(1) with { Generation = 3 };
            Changed?.Invoke();
        }

        public bool TryRunIfCurrent(SessionSnapshot expected, Action action)
        {
            if (Current != expected)
                return false;
            action();
            return true;
        }

        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password, CancellationToken token) =>
            throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken token) => throw new NotSupportedException();

        private static SessionSnapshot Snapshot(int actor) => new(actor,
            ConnectionProfile.Create("Test", "https://catalog.test"), new(actor, "operator", "Operator"),
            new Dictionary<string, SessionCapabilities>());
    }

    private sealed class Maintenance : ICatalogMaintenance
    {
        public List<CatalogEdit> Intents { get; } = [];
        public Func<CatalogEdit, CatalogWriteResult>? OnSubmit { get; init; }
        public RecoveryCheck Recovery { get; set; } = new(RecoveryStatus.Clear);

        public Task<CatalogWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CatalogKind kind, CancellationToken token) =>
            Task.FromResult(new CatalogWriteAvailability(WriteCapabilityAssessment.Supported, WriteCapabilityAssessment.Supported,
                WriteCapabilityAssessment.Supported));

        public Task<CatalogWriteResult> SubmitAsync(SessionSnapshot session, CatalogEdit edit, CancellationToken token,
            WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null)
        {
            Intents.Add(edit);
            return Task.FromResult(OnSubmit?.Invoke(edit) ?? new(new(RecoveryStatus.AdmissionRejected), []));
        }

        public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CatalogKind kind, CancellationToken token,
            WriteSettlementHandoff? settlement = null) => Task.FromResult(Recovery);

        public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, CatalogKind kind, RecoveryCheck reviewed,
            CancellationToken token, WriteSettlementHandoff? settlement = null) => throw new NotSupportedException();
    }

    private sealed class CatalogReads : IReadApi
    {
        public (CatalogKind, CatalogQuery) LastQuery { get; private set; }
        public Task<Warehouse>? WarehouseDetail { get; set; }
        public Func<int, Task<Warehouse>>? ReadWarehouse { get; set; }

        public Task<ReadPage<Customer>> ListCustomersAsync(CatalogQuery query, CancellationToken token) => Page(Customer, query);
        public Task<ReadPage<Warehouse>> ListWarehousesAsync(CatalogQuery query, CancellationToken token) => Page(Warehouse, query);
        public Task<ReadPage<Employee>> ListEmployeesAsync(CatalogQuery query, CancellationToken token) => Page(Employee, query);

        public Task<Customer> GetCustomerAsync(int id, CancellationToken token) => Detail(Customer, id);
        public Task<Warehouse> GetWarehouseAsync(int id, CancellationToken token) => ReadWarehouse?.Invoke(id) ?? WarehouseDetail ?? Detail(Warehouse, id);
        public Task<Employee> GetEmployeeAsync(int id, CancellationToken token) => Detail(Employee, id);

        private Task<ReadPage<T>> Page<T>(T row, CatalogQuery query) where T : IManagedCatalogRow
        {
            LastQuery = (row.Kind, query);
            return Task.FromResult(new ReadPage<T>([row], query.PageNumber, query.PageSize, 30));
        }

        private static Task<T> Detail<T>(T row, int id) where T : IManagedCatalogRow => id == row.Id
            ? Task.FromResult(row)
            : Task.FromException<T>(new ClientApiException(ApiFailure.Application, $"{typeof(T).Name}.NotFound", 404));

        public Func<CatalogQuery, Task<ReadPage<Product>>>? ReadProducts { get; init; }

        public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken token) =>
            ReadProducts?.Invoke(query) ?? throw new NotSupportedException();
        public Task<Product> GetProductAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<CatalogLookup>> LookupAsync(CatalogKind kind, LookupQuery query, CancellationToken token) => throw new NotSupportedException();
        public Func<SalesQuery, Task<SalesPage>>? ReadSales { get; init; }

        public Task<SalesPage> ListSalesAsync(SalesQuery query, CancellationToken token) =>
            ReadSales?.Invoke(query) ?? throw new NotSupportedException();
        public Func<long, Task<SaleDetail>>? ReadSale { get; init; }
        public Task<SaleDetail> GetSaleAsync(long id, CancellationToken token) =>
            ReadSale?.Invoke(id) ?? throw new NotSupportedException();
        public Func<ReceiptQuery, Task<ReadPage<ReceiptDetail>>>? ReadReceipts { get; init; }
        public Func<long, Task<ReceiptDetail>>? ReadReceipt { get; init; }
        public Task<ReadPage<ReceiptDetail>> ListReceiptsAsync(ReceiptQuery query, CancellationToken token) =>
            ReadReceipts?.Invoke(query) ?? throw new NotSupportedException();
        public Task<ReceiptDetail> GetReceiptAsync(long id, CancellationToken token) =>
            ReadReceipt?.Invoke(id) ?? throw new NotSupportedException();
        public Func<BalanceQuery, CancellationToken, Task<ReadPage<StockBalance>>>? ReadBalances { get; set; }
        public Task<ReadPage<StockBalance>> ListBalancesAsync(BalanceQuery query, CancellationToken token) =>
            ReadBalances?.Invoke(query, token) ?? throw new NotSupportedException();
        public Func<StockCardQuery, CancellationToken, Task<ReadPage<StockMovement>>>? ReadStockCard { get; init; }
        public Task<ReadPage<StockMovement>> ListStockCardAsync(StockCardQuery query, CancellationToken token) =>
            ReadStockCard?.Invoke(query, token) ?? throw new NotSupportedException();
    }
}
