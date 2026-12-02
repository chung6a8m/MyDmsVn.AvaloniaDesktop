namespace MyDmsVn.Client.Core.Reads;

public sealed record CatalogLookup(int Id, string Code, string Name, bool IsActive);
public sealed record Product(int Id, string Code, string Name, bool IsActive, string Unit, string? RowVersion);

public interface IManagedCatalogRow
{
    CatalogKind Kind { get; }
    int Id { get; }
    string Code { get; }
    string Name { get; }
    bool IsActive { get; }
    string? RowVersion { get; }
}

public sealed record Customer(
    int Id, string Code, string Name, bool IsActive, string? Address, string? Phone, string? TaxCode, string? RowVersion) : IManagedCatalogRow
{
    public CatalogKind Kind => CatalogKind.Customers;
}

public sealed record Warehouse(int Id, string Code, string Name, bool IsActive, string? Address, string? RowVersion) : IManagedCatalogRow
{
    public CatalogKind Kind => CatalogKind.Warehouses;
}

public sealed record Employee(
    int Id, string Code, string Name, bool IsActive, string? Phone, int? UserId, string? RowVersion) : IManagedCatalogRow
{
    public CatalogKind Kind => CatalogKind.Employees;
}

public sealed record SalesPage(
    IReadOnlyList<SaleSummary> Items, SalesQuery? NextQuery, SalesQuery? PreviousQuery);

public sealed record SaleSummary(
    long SaleId, string SaleNumber, DateOnly SaleDate, int CustomerId, string CustomerDisplayName,
    int WarehouseId, string WarehouseDisplayName, int EmployeeId, string EmployeeDisplayName,
    DocumentStatus Status, int LineCount, decimal TotalAmount);

public sealed record DocumentReference(int Id, string? DisplayName, bool IsActive);

public sealed record SaleDetail(
    long SaleId, string SaleNumber, DateOnly SaleDate, DocumentReference Customer, DocumentReference Warehouse,
    DocumentReference Employee, DocumentStatus Status, string? Note, string? PostedAtUtc, string Version,
    IReadOnlyList<SaleLine> Lines, decimal TotalAmount, decimal? TotalCost, decimal? GrossProfit);

public sealed record SaleLine(
    long SaleLineId, int LineNo, int ProductId, string Unit, decimal Quantity, decimal UnitPrice, bool IsGift,
    decimal LineAmount, decimal? PostedUnitCost, decimal? CostAmount, string? ProductDisplayName, bool ProductIsActive);

public sealed record ReceiptDetail(
    long ReceiptId, string ReceiptNumber, DateOnly ReceiptDate, DocumentReference Warehouse,
    DocumentReference Employee, DocumentStatus Status, string? Note, string? PostedAtUtc, string Version,
    IReadOnlyList<ReceiptLine> Lines);

public sealed record ReceiptLine(
    long ReceiptLineId, int LineNumber, int ProductId, decimal Quantity, decimal UnitCost,
    string? ProductDisplayName, bool ProductIsActive);

public sealed record CatalogReference(int Id, string Code, string Name, bool IsActive);

public sealed record StockBalance(
    CatalogReference Warehouse, CatalogReference Product, decimal Quantity, decimal InventoryValue, decimal? AverageUnitCost);

public sealed record StockMovement(
    CatalogReference Warehouse, CatalogReference Product, long LedgerId, string PostedAtUtc, string DocumentType,
    long DocumentId, string DocumentNumber, decimal QuantityChange, decimal ValueChange);
