namespace MyDmsVn.Client.Core.Reads;

public interface IProductReader
{
    Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken = default);
}

public interface IManagedCatalogDetailReader
{
    Task<Customer> GetCustomerAsync(int id, CancellationToken cancellationToken = default);
    Task<Warehouse> GetWarehouseAsync(int id, CancellationToken cancellationToken = default);
    Task<Employee> GetEmployeeAsync(int id, CancellationToken cancellationToken = default);
}

public interface IDocumentDetailReader
{
    Task<SaleDetail> GetSaleAsync(long saleId, CancellationToken cancellationToken = default);
    Task<ReceiptDetail> GetReceiptAsync(long receiptId, CancellationToken cancellationToken = default);
}

public interface IReadApi : IProductReader, IManagedCatalogDetailReader, IDocumentDetailReader
{
    Task<Product> GetProductAsync(int id, CancellationToken cancellationToken = default);
    Task<ReadPage<Customer>> ListCustomersAsync(CatalogQuery query, CancellationToken cancellationToken = default);
    Task<ReadPage<Warehouse>> ListWarehousesAsync(CatalogQuery query, CancellationToken cancellationToken = default);
    Task<ReadPage<Employee>> ListEmployeesAsync(CatalogQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CatalogLookup>> LookupAsync(
        CatalogKind kind, LookupQuery query, CancellationToken cancellationToken = default);

    Task<SalesPage> ListSalesAsync(SalesQuery query, CancellationToken cancellationToken = default);
    Task<ReadPage<ReceiptDetail>> ListReceiptsAsync(ReceiptQuery query, CancellationToken cancellationToken = default);
    Task<ReadPage<StockBalance>> ListBalancesAsync(BalanceQuery query, CancellationToken cancellationToken = default);
    Task<ReadPage<StockMovement>> ListStockCardAsync(StockCardQuery query, CancellationToken cancellationToken = default);
}

public sealed record ReadPage<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, long TotalCount);

public sealed record CatalogQuery(string? Search = null, int PageNumber = 1, int PageSize = 25, bool IncludeInactive = false);
public sealed record LookupQuery(string? Search = null, int Limit = 25);
public enum CatalogKind { Products, Customers, Warehouses, Employees }
public enum DocumentStatus { Draft, Posted }

public sealed record SalesQuery(
    DateOnly? FromDate = null, DateOnly? ToDate = null, int? CustomerId = null, int? WarehouseId = null,
    int? EmployeeId = null, DocumentStatus? Status = null, int? ProductId = null,
    string? Search = null, int PageSize = 25, string? Cursor = null);

public sealed record ReceiptQuery(
    int PageNumber = 1, int PageSize = 25, int? WarehouseId = null, DocumentStatus? Status = null, string? Search = null);

public sealed record BalanceQuery(
    int PageNumber = 1, int PageSize = 25, int? WarehouseId = null, int? ProductId = null, string? Search = null);

public sealed record StockCardQuery(
    int WarehouseId, int ProductId, int PageNumber = 1, int PageSize = 25,
    DateTimeOffset? FromUtc = null, DateTimeOffset? ToUtc = null);
