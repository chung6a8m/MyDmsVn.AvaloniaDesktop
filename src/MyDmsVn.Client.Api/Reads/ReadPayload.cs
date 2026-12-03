using System.Globalization;
using System.Text.Json;
using MyDmsVn.Client.Core.Reads;
using static MyDmsVn.Client.Api.Reads.ReadFields;

namespace MyDmsVn.Client.Api.Reads;

internal static class ReadPayload
{
    private const decimal QuantityMax = 99999999999999.9999m;
    private const decimal PriceMax = 999999999999999.9999m;
    private const decimal AmountMax = 999999999999999999999999.9999m;
    private const decimal CostMax = 99999999999999999999.99999999m;

    internal static Product Product(JsonElement data) => Object(data, fields =>
        new Product(fields.Int("id"), fields.Text("code"), fields.Text("name"), fields.Boolean("isActive"),
            fields.Text("unit"), fields.OptionalNullableVersion("rowVersion")));

    // Native Catalog JSON omits null properties on directly mapped DTOs.
    internal static Customer Customer(JsonElement data) => Object(data, fields =>
        new Customer(fields.Int("id"), fields.Text("code"), fields.Text("name"), fields.Boolean("isActive"),
            fields.OptionalNullableText("address"), fields.OptionalNullableText("phone"), fields.OptionalNullableText("taxCode"),
            fields.OptionalNullableVersion("rowVersion")));

    internal static Warehouse Warehouse(JsonElement data) => Object(data, fields =>
        new Warehouse(fields.Int("id"), fields.Text("code"), fields.Text("name"), fields.Boolean("isActive"),
            fields.OptionalNullableText("address"), fields.OptionalNullableVersion("rowVersion")));

    internal static Employee Employee(JsonElement data) => Object(data, fields =>
        new Employee(fields.Int("id"), fields.Text("code"), fields.Text("name"), fields.Boolean("isActive"),
            fields.OptionalNullableText("phone"), fields.OptionalNullableInt("userId"), fields.OptionalNullableVersion("rowVersion")));

    internal static IReadOnlyList<CatalogLookup> Lookups(JsonElement data) => Array(data, item => Object(item, fields =>
        new CatalogLookup(fields.Int("id"), fields.Text("code"), fields.Text("name"), fields.Boolean("isActive"))));

    internal static ReadPage<T> CatalogPage<T>(JsonElement data, Func<JsonElement, T> read) =>
        Object(data, fields => new ReadPage<T>(fields.OptionalArray("items", read),
            fields.Int("pageNumber"), fields.Int("pageSize", 200), fields.NumericCount("totalCount")));

    internal static SalesPage Sales(JsonElement data, SalesQuery query) => Object(data, fields =>
    {
        var items = Array(fields.Required("items"), SaleSummary);
        if (items.Count > query.PageSize)
            throw new JsonException("Sales page exceeds the requested keyset page size.");
        string? nextCursor = fields.Cursor("nextCursor");
        string? previousCursor = fields.Cursor("previousCursor");
        return new SalesPage(items, nextCursor is null ? null : query with { Cursor = nextCursor },
            previousCursor is null ? null : query with { Cursor = previousCursor });
    });

    internal static SaleDetail Sale(JsonElement data) => Object(data, fields =>
    {
        var status = fields.Status("status");
        string? postedAt = fields.OptionalUtc("postedAtUtc");
        decimal? totalCost = fields.OptionalDecimal("totalCost", 4, AmountMax);
        decimal? grossProfit = fields.OptionalDecimal("grossProfit", 4, AmountMax, signed: true);
        bool posted = status == DocumentStatus.Posted;
        if (posted != (postedAt is not null) || posted != totalCost.HasValue || posted != grossProfit.HasValue)
            throw new JsonException("Sale posting fields conflict with its status.");

        var lines = Array(fields.Required("lines"), line => SaleLine(line, posted));
        ValidateLines(lines, line => line.SaleLineId, line => line.LineNo);
        return new SaleDetail(fields.LongString("saleId"), fields.Text("saleNumber"), fields.Date("saleDate"),
            DocumentReference(fields, "customer", nullable: false), DocumentReference(fields, "warehouse", nullable: false),
            DocumentReference(fields, "employee", nullable: false), status, fields.OptionalText("note"),
            postedAt, fields.Version("version"), lines, fields.Decimal("totalAmount", 4, AmountMax), totalCost, grossProfit);
    });

    internal static ReadPage<ReceiptDetail> Receipts(JsonElement data) => Web3Page(data, Receipt);

    internal static ReceiptDetail Receipt(JsonElement data) => Object(data, fields =>
    {
        var status = fields.Status("status");
        string? postedAt = fields.NullableUtc("postedAtUtc");
        if ((status == DocumentStatus.Posted) != (postedAt is not null))
            throw new JsonException("Receipt posting time conflicts with its status.");

        var lines = Array(fields.Required("lines"), ReceiptLine);
        ValidateLines(lines, line => line.ReceiptLineId, line => line.LineNumber);
        if (lines.Select(line => line.ProductId).Distinct().Count() != lines.Count)
            throw new JsonException("Receipt lines must have unique products.");

        return new ReceiptDetail(fields.LongString("receiptId"), fields.Text("receiptNumber"), fields.Date("receiptDate"),
            DocumentReference(fields, "warehouse", nullable: true), DocumentReference(fields, "employee", nullable: true),
            status, fields.NullableText("note"), postedAt, fields.Version("version"), lines);
    });

    internal static ReadPage<StockBalance> Balances(JsonElement data, BalanceQuery? query = null)
    {
        var page = Web3Page(data, Balance);
        var identities = new HashSet<(int Warehouse, int Product)>();
        foreach (var row in page.Items)
        {
            if ((query?.WarehouseId is { } warehouse && row.Warehouse.Id != warehouse)
                || (query?.ProductId is { } product && row.Product.Id != product))
                throw new JsonException("Balance row is outside the requested filters.");
            if (!identities.Add((row.Warehouse.Id, row.Product.Id)))
                throw new JsonException("Duplicate balance identity in the page.");
        }
        return page;
    }

    internal static ReadPage<StockMovement> StockCards(JsonElement data, StockCardQuery? query = null)
    {
        var page = Web3Page(data, StockMovement);
        var ledgerIds = new HashSet<long>();
        DateTimeOffset previousTime = DateTimeOffset.MinValue;
        long previousId = 0;
        foreach (var row in page.Items)
        {
            var instant = DateTimeOffset.Parse(row.PostedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
            if (query is not null && (row.Warehouse.Id != query.WarehouseId || row.Product.Id != query.ProductId
                || instant < query.FromUtc || instant > query.ToUtc))
                throw new JsonException("Stock movement is outside the requested filters.");
            if (!ledgerIds.Add(row.LedgerId) || instant < previousTime
                || (instant == previousTime && row.LedgerId <= previousId))
                throw new JsonException("Duplicate or out-of-order stock movement in the page.");
            previousTime = instant;
            previousId = row.LedgerId;
        }
        return page;
    }

    private static StockBalance Balance(JsonElement data) => Object(data, fields =>
    {
        decimal quantity = fields.Decimal("quantity", 4, QuantityMax);
        decimal value = fields.Decimal("inventoryValue", 4, AmountMax);
        decimal? average = fields.NullableDecimal("averageUnitCost", 8, CostMax);
        if ((quantity == 0 && (value != 0 || average.HasValue)) || (quantity > 0 && !average.HasValue))
            throw new JsonException("The balance has inconsistent stock and valuation fields.");

        return new StockBalance(CatalogReference(fields, "warehouse"), CatalogReference(fields, "product"),
            quantity, value, average);
    });

    private static StockMovement StockMovement(JsonElement data) => Object(data, fields =>
    {
        string type = fields.Text("documentType");
        string number = fields.Text("documentNumber");
        decimal quantity = fields.Decimal("quantityChange", 4, QuantityMax, signed: true);
        decimal value = fields.Decimal("valueChange", 4, AmountMax, signed: true);
        bool validMovement = type switch
        {
            "GoodsReceipt" => quantity > 0 && value >= 0,
            "SalesReceipt" => quantity < 0 && value <= 0,
            _ => quantity != 0
        };
        if (type.Length == 0 || number.Length == 0 || !validMovement)
            throw new JsonException("Invalid stock movement.");

        return new StockMovement(CatalogReference(fields, "warehouse"), CatalogReference(fields, "product"),
            fields.LongString("ledgerId"), fields.Utc("postedAtUtc"), type, fields.LongString("documentId"),
            number, quantity, value);
    });

    private static ReadPage<T> Web3Page<T>(JsonElement data, Func<JsonElement, T> read) => Object(data, fields =>
    {
        int pageSize = fields.Int("pageSize", 200);
        var rows = Array(fields.Required("items"), read);
        if (rows.Count > pageSize)
            throw new JsonException("A WEB3 page contains more rows than its page size.");
        return new ReadPage<T>(rows, fields.Int("pageNumber"), pageSize, fields.LongString("totalCount", allowZero: true));
    });

    private static SaleSummary SaleSummary(JsonElement data) => Object(data, fields =>
        new SaleSummary(fields.LongString("saleId"), fields.Text("saleNumber"), fields.Date("saleDate"),
            fields.Int("customerId"), fields.Text("customerDisplayName"), fields.Int("warehouseId"),
            fields.Text("warehouseDisplayName"), fields.Int("employeeId"), fields.Text("employeeDisplayName"),
            fields.Status("status"), fields.Int("lineCount"), fields.Decimal("totalAmount", 4, AmountMax)));

    private static SaleLine SaleLine(JsonElement data, bool posted) => Object(data, fields =>
    {
        decimal? postedUnitCost = fields.OptionalDecimal("postedUnitCost", 8, CostMax);
        decimal? costAmount = fields.OptionalDecimal("costAmount", 4, AmountMax);
        if (posted != postedUnitCost.HasValue || posted != costAmount.HasValue)
            throw new JsonException("Sale line cost fields conflict with the sale status.");

        return new SaleLine(fields.LongString("saleLineId"), fields.Int("lineNo"), fields.Int("productId"),
            fields.Text("unit"), fields.Decimal("qty", 4, QuantityMax, positive: true),
            fields.Decimal("unitPrice", 4, PriceMax), fields.Boolean("isGift"), fields.Decimal("lineAmount", 4, AmountMax),
            postedUnitCost, costAmount, fields.OptionalText("productDisplayName"), fields.Boolean("productIsActive"));
    });

    private static ReceiptLine ReceiptLine(JsonElement data) => Object(data, fields =>
        new ReceiptLine(fields.LongString("receiptLineId"), fields.Int("lineNumber"), fields.Int("productId"),
            fields.Decimal("quantity", 4, QuantityMax, positive: true), fields.Decimal("unitCost", 4, PriceMax),
            fields.NullableText("productDisplayName"), fields.Boolean("productIsActive")));

    private static DocumentReference DocumentReference(ReadFields fields, string prefix, bool nullable) =>
        new(fields.Int(prefix + "Id"),
            nullable ? fields.NullableText(prefix + "DisplayName") : fields.OptionalText(prefix + "DisplayName"),
            fields.Boolean(prefix + "IsActive"));

    private static CatalogReference CatalogReference(ReadFields fields, string prefix) =>
        new(fields.Int(prefix + "Id"), fields.Text(prefix + "Code"),
            fields.Text(prefix + "Name"), fields.Boolean(prefix + "IsActive"));

    private static void ValidateLines<T>(IReadOnlyList<T> lines, Func<T, long> id, Func<T, int> number)
    {
        if (lines.Count is < 1 or > 200)
            throw new JsonException("Invalid document line count.");
        var identities = new HashSet<long>();
        for (int index = 0; index < lines.Count; index++)
        {
            if (number(lines[index]) != index + 1 || !identities.Add(id(lines[index])))
                throw new JsonException("Invalid document line identity or order.");
        }
    }
}
