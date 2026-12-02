using System.Globalization;
using System.Text;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.Client.Api.Reads;

internal static class ReadRoutes
{
    private const string Catalog = "/api/v1/catalog/";
    private const string SalesReceipts = "/api/v1/sales-receipts";
    private const string GoodsReceipts = "/api/v1/goods-receipts";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static string CatalogList(string plural, CatalogQuery query) => Query(
        Catalog + plural,
        ("pageNumber", Positive(query.PageNumber, nameof(query.PageNumber))), ("pageSize", PageSize(query.PageSize)),
        ("search", Text(query.Search, 256, nameof(query.Search))),
        ("includeInactive", query.IncludeInactive ? "true" : null));

    internal static string CatalogDetail(string plural, int id) => Catalog + plural + "/" + Positive(id, nameof(id));

    internal static string Lookup(CatalogKind kind, LookupQuery query)
    {
        string plural = kind switch
        {
            CatalogKind.Products => "products",
            CatalogKind.Customers => "customers",
            CatalogKind.Warehouses => "warehouses",
            CatalogKind.Employees => "employees",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return Query(Catalog + plural + "/lookup",
            ("limit", PageSize(query.Limit, nameof(query.Limit))), ("search", Text(query.Search, 256, nameof(query.Search))));
    }

    internal static string Sales(SalesQuery query)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(query.ToDate ?? DateOnly.MaxValue, query.FromDate ?? DateOnly.MinValue);
        if (query.Cursor is { Length: 0 })
            throw new ArgumentException("A supplied cursor must be nonempty.", nameof(query.Cursor));
        return Query(SalesReceipts,
            ("pageSize", PageSize(query.PageSize)),
            ("fromDate", CalendarDate(query.FromDate)), ("toDate", CalendarDate(query.ToDate)),
            ("customerId", OptionalPositive(query.CustomerId, nameof(query.CustomerId))),
            ("warehouseId", OptionalPositive(query.WarehouseId, nameof(query.WarehouseId))),
            ("employeeId", OptionalPositive(query.EmployeeId, nameof(query.EmployeeId))),
            ("status", Status(query.Status)), ("productId", OptionalPositive(query.ProductId, nameof(query.ProductId))),
            ("search", Text(query.Search?.Trim(), 256, nameof(query.Search))),
            ("cursor", Text(query.Cursor, 4096, nameof(query.Cursor))));
    }

    internal static string Sale(long id) => SalesReceipts + "/" + Positive(id, nameof(id));

    internal static string Receipts(ReceiptQuery query) => Query(
        GoodsReceipts, ("pageNumber", Positive(query.PageNumber, nameof(query.PageNumber))),
        ("pageSize", PageSize(query.PageSize)), ("warehouseId", OptionalPositive(query.WarehouseId, nameof(query.WarehouseId))),
        ("status", Status(query.Status)), ("search", Text(query.Search, 128, nameof(query.Search))));

    internal static string Receipt(long id) => GoodsReceipts + "/" + Positive(id, nameof(id));

    internal static string Balances(BalanceQuery query) => Query(
        "/api/v1/inventory/balances",
        ("pageNumber", Positive(query.PageNumber, nameof(query.PageNumber))), ("pageSize", PageSize(query.PageSize)),
        ("warehouseId", OptionalPositive(query.WarehouseId, nameof(query.WarehouseId))),
        ("productId", OptionalPositive(query.ProductId, nameof(query.ProductId))),
        ("search", Text(query.Search, 256, nameof(query.Search))));

    internal static string StockCards(StockCardQuery query)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(query.ToUtc ?? DateTimeOffset.MaxValue, query.FromUtc ?? DateTimeOffset.MinValue);
        return Query("/api/v1/inventory/stock-card",
            ("pageNumber", Positive(query.PageNumber, nameof(query.PageNumber))), ("pageSize", PageSize(query.PageSize)),
            ("warehouseId", Positive(query.WarehouseId, nameof(query.WarehouseId))),
            ("productId", Positive(query.ProductId, nameof(query.ProductId))),
            ("fromUtc", Utc(query.FromUtc)), ("toUtc", Utc(query.ToUtc)));
    }

    private static string Query(string path, params (string Name, string? Value)[] fields) =>
        path + "?" + string.Join("&", fields.Where(field => field.Value is not null)
            .Select(field => field.Name + "=" + Uri.EscapeDataString(field.Value!)));

    private static string? Text(string? value, int maximum, string parameter)
    {
        if (value is null)
            return null;
        if (value.Length > maximum || value.Contains('\0'))
            throw new ArgumentException($"Text must be at most {maximum} UTF-16 units with no NUL.", parameter);
        try
        {
            StrictUtf8.GetByteCount(value);
        }
        catch (EncoderFallbackException ex)
        {
            throw new ArgumentException("Expected well-formed Unicode.", parameter, ex);
        }
        return value;
    }

    private static string Positive(long value, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, parameter);
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string? OptionalPositive(int? value, string parameter) =>
        value.HasValue ? Positive((long)value.Value, parameter) : null;

    private static string PageSize(int size, string parameter = "pageSize")
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 200, parameter);
        return Positive(size, parameter);
    }

    private static string? CalendarDate(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Utc(DateTimeOffset? instant) =>
        instant?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    private static string? Status(DocumentStatus? status) => status switch
    {
        null => null,
        DocumentStatus.Draft => "Draft",
        DocumentStatus.Posted => "Posted",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}
