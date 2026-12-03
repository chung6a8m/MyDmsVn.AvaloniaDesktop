using Avalonia.Headless.XUnit;
using MyDmsVn.AvaloniaDesktop.Features.Inventory;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    private static readonly CatalogReference InventoryWarehouse = new(1, "K1", "Kho một", true);
    private static readonly CatalogReference InventoryProduct = new(7, "SP7", "Sản phẩm", false);
    private static readonly StockBalance InventoryBalance = new(InventoryWarehouse, InventoryProduct, 1.2345m, 0, null);

    [AvaloniaFact]
    public async Task Inventory_discards_an_older_filter_even_when_the_transport_ignores_cancellation()
    {
        var first = new TaskCompletionSource<ReadPage<StockBalance>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken oldToken = default;
        var reads = new CatalogReads
        {
            ReadBalances = (query, token) =>
            {
                if (query.ProductId is null)
                {
                    oldToken = token;
                    return first.Task;
                }
                Assert.Equal(7, query.ProductId);
                return Task.FromResult(new ReadPage<StockBalance>([InventoryBalance], 1, 25, 1));
            }
        };
        using var vm = new InventoryViewModel(new CatalogSession(), reads);
        vm.Activate();
        var pending = Assert.IsAssignableFrom<Task>(vm.RefreshCommand.ExecutionTask);
        vm.ProductId = "7";
        Assert.True(oldToken.IsCancellationRequested);
        Assert.Empty(vm.Balances);
        await vm.RefreshCommand.ExecuteAsync(null);
        first.SetResult(new([InventoryBalance with { Quantity = 999 }], 1, 25, 1));
        await pending;
        Assert.Same(InventoryBalance, Assert.Single(vm.Balances));
        Assert.NotEmpty(vm.DataTime);
    }

    [AvaloniaFact]
    public async Task Inventory_clears_actor_data_on_session_change_and_on_offline_or_denied_refresh()
    {
        var session = new CatalogSession();
        var late = new TaskCompletionSource<ReadPage<StockBalance>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = new CatalogReads
        {
            ReadBalances = (_, _) => late.Task
        };
        using var vm = new InventoryViewModel(session, reads);
        vm.Activate();
        var pending = Assert.IsAssignableFrom<Task>(vm.RefreshCommand.ExecutionTask);
        session.SwitchActor();
        late.SetResult(new([InventoryBalance], 1, 25, 1));
        await pending;
        Assert.Empty(vm.Balances);

        reads.ReadBalances = (_, _) => Task.FromResult(new ReadPage<StockBalance>([InventoryBalance], 1, 25, 1));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(vm.Balances);

        reads.ReadBalances = (_, _) => Task.FromException<ReadPage<StockBalance>>(new ClientApiException(ApiFailure.Forbidden));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(vm.Balances);
        Assert.Empty(vm.DataTime);
        Assert.Contains("quyền", vm.Status);

        reads.ReadBalances = (_, _) => Task.FromException<ReadPage<StockBalance>>(new ClientApiException(ApiFailure.Network));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(vm.Balances);
        Assert.Contains("kết nối", vm.Status);
    }

    [AvaloniaFact]
    public async Task Inventory_accepts_equivalent_session_refresh_and_rejects_late_data_after_revocation()
    {
        var session = new CatalogSession();
        session.ChangeInventoryCapability(true);
        var original = new TaskCompletionSource<ReadPage<StockBalance>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = new CatalogReads { ReadBalances = (_, _) => original.Task };
        using var vm = new InventoryViewModel(session, reads);
        vm.Activate();
        var pending = Assert.IsAssignableFrom<Task>(vm.RefreshCommand.ExecutionTask);
        session.ChangeInventoryCapability(true);
        original.SetResult(new([InventoryBalance], 1, 25, 1));
        await pending;
        Assert.Single(vm.Balances);

        var late = new TaskCompletionSource<ReadPage<StockBalance>>(TaskCreationOptions.RunContinuationsAsynchronously);
        reads.ReadBalances = (_, _) => late.Task;
        pending = vm.RefreshCommand.ExecuteAsync(null);
        session.ChangeInventoryCapability(false);
        late.SetResult(new([InventoryBalance], 1, 25, 1));
        await pending;
        Assert.Empty(vm.Balances);
        Assert.Empty(vm.DataTime);
    }

    [AvaloniaFact]
    public async Task Inventory_pages_server_counts_without_narrowing_and_reloads_after_leaving()
    {
        var queries = new List<BalanceQuery>();
        var current = InventoryBalance;
        var reads = new CatalogReads
        {
            ReadBalances = (query, _) =>
            {
                queries.Add(query);
                return Task.FromResult(new ReadPage<StockBalance>(query.PageNumber == 2 ? [] : [current],
                    query.PageNumber, 25, long.MaxValue));
            }
        };
        using var vm = new InventoryViewModel(new CatalogSession(), reads);
        vm.Activate();
        Assert.Single(vm.Balances);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Empty(vm.Balances);
        Assert.Contains("Trang 2", vm.PageStatus);
        Assert.True(vm.NextCommand.CanExecute(null));
        await vm.PreviousCommand.ExecuteAsync(null);
        vm.Deactivate();
        Assert.Empty(vm.Balances);
        current = current with { Quantity = 2.2345m };
        vm.Activate();
        Assert.Equal(2.2345m, Assert.Single(vm.Balances).Quantity);
        Assert.Equal(new[] { 1, 2, 1, 1 }, queries.Select(query => query.PageNumber));
    }

    [AvaloniaFact]
    public async Task Inventory_reports_validation_failure_from_route_construction()
    {
        var reads = new CatalogReads
        {
            ReadBalances = (query, _) => query.Search is null
                ? Task.FromResult(new ReadPage<StockBalance>([InventoryBalance], 1, 25, 1))
                : throw new ArgumentException("Malformed UTF-16")
        };
        using var vm = new InventoryViewModel(new CatalogSession(), reads);
        vm.Activate();
        vm.Search = "\uD83D";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(vm.Balances);
        Assert.Contains("không hợp lệ", vm.Status);
    }

    [AvaloniaFact]
    public async Task Inventory_uses_vietnam_calendar_dates_and_preserves_signed_stock_card_values()
    {
        StockCardQuery? captured = null;
        var movement = new StockMovement(InventoryWarehouse, InventoryProduct, 13, "2026-12-02T17:00:00.0000001Z",
            "SalesReceipt", 8, "S8", -1.1234m, -2.5678m);
        var reads = new CatalogReads
        {
            ReadBalances = (_, _) => Task.FromException<ReadPage<StockBalance>>(new ClientApiException(ApiFailure.Forbidden)),
            ReadStockCard = (query, _) =>
            {
                captured = query;
                return Task.FromResult(new ReadPage<StockMovement>([movement], 1, 25, 1));
            }
        };
        using var vm = new InventoryViewModel(new CatalogSession(), reads);
        vm.Activate();
        vm.ShowStockCardCommand.Execute(null);
        vm.WarehouseId = "1";
        vm.ProductId = "7";
        vm.FromDate = "2026-12-03";
        vm.ToDate = "2026-12-02";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Null(captured);
        vm.ToDate = "2026-12-03";
        await vm.RefreshCommand.ExecuteAsync(null);
        var query = Assert.IsType<StockCardQuery>(captured);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 17, 0, 0, TimeSpan.Zero), query.FromUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero).AddTicks(-1), query.ToUtc);
        Assert.Same(movement, Assert.Single(vm.Movements));
        Assert.Equal("2026-12-03", vm.FromDate);
    }
}
