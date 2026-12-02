using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IReadApi
{
    public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("products", query, ReadPayload.Product, cancellationToken);

    public Task<Product> GetProductAsync(int id, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.CatalogDetail("products", id), ReadPayload.Product, cancellationToken);

    public Task<ReadPage<Customer>> ListCustomersAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("customers", query, ReadPayload.Customer, cancellationToken);

    public Task<Customer> GetCustomerAsync(int id, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.CatalogDetail("customers", id), ReadPayload.Customer, cancellationToken);

    public Task<ReadPage<Warehouse>> ListWarehousesAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("warehouses", query, ReadPayload.Warehouse, cancellationToken);

    public Task<Warehouse> GetWarehouseAsync(int id, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.CatalogDetail("warehouses", id), ReadPayload.Warehouse, cancellationToken);

    public Task<ReadPage<Employee>> ListEmployeesAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("employees", query, ReadPayload.Employee, cancellationToken);

    public Task<Employee> GetEmployeeAsync(int id, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.CatalogDetail("employees", id), ReadPayload.Employee, cancellationToken);

    public Task<IReadOnlyList<CatalogLookup>> LookupAsync(
        CatalogKind kind, LookupQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Lookup(kind, query), ReadPayload.Lookups, cancellationToken);

    public Task<SalesPage> ListSalesAsync(SalesQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Sales(query), data => ReadPayload.Sales(data, query), cancellationToken);

    public Task<SaleDetail> GetSaleAsync(long saleId, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Sale(saleId), ReadPayload.Sale, cancellationToken);

    public Task<ReadPage<ReceiptDetail>> ListReceiptsAsync(ReceiptQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Receipts(query), ReadPayload.Receipts, cancellationToken);

    public Task<ReceiptDetail> GetReceiptAsync(long receiptId, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Receipt(receiptId), ReadPayload.Receipt, cancellationToken);

    public Task<ReadPage<StockBalance>> ListBalancesAsync(BalanceQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Balances(query), ReadPayload.Balances, cancellationToken);

    public Task<ReadPage<StockMovement>> ListStockCardAsync(StockCardQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.StockCards(query), ReadPayload.StockCards, cancellationToken);

    private Task<ReadPage<T>> ListCatalogAsync<T>(
        string plural, CatalogQuery query, Func<JsonElement, T> decodeItem, CancellationToken cancellationToken) =>
        GetAsync(ReadRoutes.CatalogList(plural, query), data => ReadPayload.CatalogPage(data, decodeItem), cancellationToken);
}
