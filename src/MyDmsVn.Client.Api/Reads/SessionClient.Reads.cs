using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IReadApi
{
    public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("products", query, ReadPayload.Product, cancellationToken);

    public Task<Product> GetProductAsync(int id, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.CatalogDetail("products", id), id, ReadPayload.Product, static item => item.Id, cancellationToken);

    public Task<ReadPage<Customer>> ListCustomersAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("customers", query, ReadPayload.Customer, cancellationToken);

    public Task<Customer> GetCustomerAsync(int id, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.CatalogDetail("customers", id), id, ReadPayload.Customer, static item => item.Id, cancellationToken);

    public Task<ReadPage<Warehouse>> ListWarehousesAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("warehouses", query, ReadPayload.Warehouse, cancellationToken);

    public Task<Warehouse> GetWarehouseAsync(int id, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.CatalogDetail("warehouses", id), id, ReadPayload.Warehouse, static item => item.Id, cancellationToken);

    public Task<ReadPage<Employee>> ListEmployeesAsync(CatalogQuery query, CancellationToken cancellationToken = default) =>
        ListCatalogAsync("employees", query, ReadPayload.Employee, cancellationToken);

    public Task<Employee> GetEmployeeAsync(int id, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.CatalogDetail("employees", id), id, ReadPayload.Employee, static item => item.Id, cancellationToken);

    public Task<IReadOnlyList<CatalogLookup>> LookupAsync(
        CatalogKind kind, LookupQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Lookup(kind, query), data =>
        {
            var items = ReadPayload.Lookups(data);
            if (items.Count > query.Limit)
                throw new JsonException("Catalog lookup exceeds the requested limit.");
            return items;
        }, cancellationToken);

    public Task<SalesPage> ListSalesAsync(SalesQuery query, CancellationToken cancellationToken = default) =>
        GetAsync(ReadRoutes.Sales(query), data => ReadPayload.Sales(data, query), cancellationToken);

    public Task<SaleDetail> GetSaleAsync(long saleId, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.Sale(saleId), saleId, ReadPayload.Sale, static item => item.SaleId, cancellationToken);

    public Task<ReadPage<ReceiptDetail>> ListReceiptsAsync(ReceiptQuery query, CancellationToken cancellationToken = default) =>
        GetPageAsync(ReadRoutes.Receipts(query), query.PageNumber, query.PageSize, ReadPayload.Receipts, cancellationToken);

    public Task<ReceiptDetail> GetReceiptAsync(long receiptId, CancellationToken cancellationToken = default) =>
        GetDetailAsync(ReadRoutes.Receipt(receiptId), receiptId, ReadPayload.Receipt, static item => item.ReceiptId, cancellationToken);

    public Task<ReadPage<StockBalance>> ListBalancesAsync(BalanceQuery query, CancellationToken cancellationToken = default) =>
        GetPageAsync(ReadRoutes.Balances(query), query.PageNumber, query.PageSize,
            data => ReadPayload.Balances(data, query), cancellationToken);

    public Task<ReadPage<StockMovement>> ListStockCardAsync(StockCardQuery query, CancellationToken cancellationToken = default) =>
        GetPageAsync(ReadRoutes.StockCards(query), query.PageNumber, query.PageSize,
            data => ReadPayload.StockCards(data, query), cancellationToken);

    private Task<ReadPage<T>> ListCatalogAsync<T>(
        string plural, CatalogQuery query, Func<JsonElement, T> decodeItem, CancellationToken cancellationToken) =>
        GetPageAsync(ReadRoutes.CatalogList(plural, query), query.PageNumber, query.PageSize,
            data => ReadPayload.CatalogPage(data, decodeItem), cancellationToken);

    private Task<T> GetDetailAsync<T>(string path, long requestedId, Func<JsonElement, T> decode,
        Func<T, long> identity, CancellationToken cancellationToken) =>
        GetAsync(path, data =>
        {
            var item = decode(data);
            if (identity(item) != requestedId)
                throw new JsonException("Detail response does not match the requested entity.");
            return item;
        }, cancellationToken);

    private Task<ReadPage<T>> GetPageAsync<T>(string path, int pageNumber, int pageSize,
        Func<JsonElement, ReadPage<T>> decode, CancellationToken cancellationToken) =>
        GetAsync(path, data =>
        {
            var page = decode(data);
            if (page.PageNumber != pageNumber || page.PageSize != pageSize || page.Items.Count > pageSize)
                throw new JsonException("Page response does not match the requested pagination.");
            return page;
        }, cancellationToken);
}
