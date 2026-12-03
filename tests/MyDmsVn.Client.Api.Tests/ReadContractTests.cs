using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.Client.Api.Tests;

public sealed class ReadContractTests
{
    [Fact]
    public void Sales_keeps_large_ids_line_order_duplicate_products_and_signed_cost()
    {
        var posted = ReadPayload.Sale(Fixture("web2-v1", "sales-get-posted-response.json"));
        Assert.Equal(long.MaxValue, posted.SaleId);
        Assert.Equal(new long[] { 9007199254740993, 9007199254740994, long.MaxValue },
            posted.Lines.Select(line => line.SaleLineId));
        Assert.All(posted.Lines, line => Assert.Equal(104, line.ProductId));
        Assert.Equal(1.00000001m, posted.Lines[0].PostedUnitCost);
        Assert.Equal(-0.7500m, posted.GrossProfit);
        Assert.True(posted.Lines[2].IsGift);
        Assert.Equal("AAAAAAAAAAM=", posted.Version);
        Assert.Equal(new DateOnly(2024, 2, 29), posted.SaleDate);
    }

    [Fact]
    public void Draft_wire_distinguishes_Sales_omission_and_WEB3_required_null()
    {
        JsonElement sale = Fixture("web2-v1", "sales-get-draft-response.json");
        JsonElement receipt = Fixture("web3-v1", "receipt-get-draft-response.json");
        Assert.Null(ReadPayload.Sale(sale).PostedAtUtc);
        Assert.Null(ReadPayload.Receipt(receipt).PostedAtUtc);
        Assert.Throws<JsonException>(() => ReadPayload.Sale(Edit(sale, obj => obj["postedAtUtc"] = null)));
        Assert.Throws<JsonException>(() => ReadPayload.Receipt(Edit(receipt, obj => obj.Remove("postedAtUtc"))));
    }

    [Fact]
    public void WEB3_inventory_retains_signed_movements_and_UTC_precision()
    {
        var card = ReadPayload.StockCards(Fixture("web3-v1", "stock-card-response.json"));
        Assert.Equal(2L, card.TotalCount);
        Assert.Equal(long.MaxValue, card.Items[1].LedgerId);
        Assert.Equal("-4.0000", card.Items[1].QuantityChange.ToString(CultureInfo.InvariantCulture));
        Assert.Equal("2026-11-01T02:03:05.1234567Z", card.Items[1].PostedAtUtc);
        var balances = ReadPayload.Balances(Fixture("web3-v1", "balances-zero-response.json"));
        Assert.Equal(0m, balances.Items[0].Quantity);
        Assert.Null(balances.Items[0].AverageUnitCost);
    }

    [Theory]
    [InlineData("saleId", "9223372036854775807")]
    [InlineData("saleId", "\"01\"")]
    [InlineData("saleId", "\"9223372036854775808\"")]
    [InlineData("totalAmount", "\"2,5001\"")]
    [InlineData("totalAmount", "\"2.50010\"")]
    [InlineData("totalAmount", "2.5001")]
    [InlineData("saleDate", "\"2026-02-29\"")]
    [InlineData("saleDate", "\"0001-01-01\"")]
    [InlineData("version", "\"AAAAAAAAAAM= \"")]
    [InlineData("employeeId", "\"103\"")]
    [InlineData("extra", "true")]
    public void Sales_rejects_invalid_wire_members(string field, string json)
    {
        var sale = Fixture("web2-v1", "sales-get-draft-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.Sale(Edit(sale, obj => obj[field] = JsonNode.Parse(json))));
    }

    [Fact]
    public void Rejects_duplicate_members_even_when_values_match()
    {
        using var document = JsonDocument.Parse("""
            {"id":1,"id":1,"code":"A","name":"Sản phẩm","unit":"cái","isActive":true}
            """);
        Assert.Throws<JsonException>(() => ReadPayload.Product(document.RootElement));
    }

    [Fact]
    public void Catalog_and_WEB3_page_counts_use_distinct_wire_types()
    {
        using var catalog = JsonDocument.Parse("""
            {"items":[{"id":104,"code":"SP104","name":"Sản phẩm cũ","unit":"cái","isActive":true}],
            "pageNumber":2,"pageSize":25,"totalCount":9007199254740993}
            """);
        var page = ReadPayload.CatalogPage(catalog.RootElement, ReadPayload.Product);
        Assert.Equal(9007199254740993L, page.TotalCount);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal("cái", Assert.Single(page.Items).Unit);
        Assert.Throws<JsonException>(() => ReadPayload.CatalogPage(
            Edit(catalog.RootElement, obj => obj["totalCount"] = "1"), ReadPayload.Product));
        Assert.Empty(ReadPayload.CatalogPage(
            Edit(catalog.RootElement, obj => obj["items"] = null), ReadPayload.Product).Items);
        Assert.Empty(ReadPayload.CatalogPage(
            Edit(catalog.RootElement, obj => obj.Remove("items")), ReadPayload.Product).Items);
        var receipt = Fixture("web3-v1", "receipt-list-empty-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.Receipts(Edit(receipt, obj => obj["totalCount"] = 0)));
    }

    [Fact]
    public void Query_paths_encode_search_and_opaque_cursor_once()
    {
        Assert.Equal("/api/v1/catalog/products?pageNumber=2&pageSize=25&search=c%C3%A1i%20%2B%20%25%26&includeInactive=true",
            ReadRoutes.CatalogList("products", new CatalogQuery("cái + %&", 2, IncludeInactive: true)));
        Assert.Equal("/api/v1/sales-receipts?pageSize=25&fromDate=2024-02-29&cursor=opaque%2B%2F%3D%2B%252F",
            ReadRoutes.Sales(new SalesQuery(FromDate: new DateOnly(2024, 2, 29), Cursor: "opaque+/=+%2F")));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReadRoutes.Receipts(new ReceiptQuery(PageSize: 201)));
    }

    [Fact]
    public void Sales_continuations_retain_filters_and_page_size()
    {
        var source = Fixture("web2-v1", "sales-list-response.json");
        var query = new SalesQuery(Status: DocumentStatus.Posted, ProductId: 104, Search: "Sản phẩm", PageSize: 1);
        SalesPage terminal = ReadPayload.Sales(source, query);
        Assert.Null(terminal.NextQuery);
        Assert.Null(terminal.PreviousQuery);
        Assert.Equal(long.MaxValue, Assert.Single(terminal.Items).SaleId);

        var page = ReadPayload.Sales(Edit(source, obj => obj["nextCursor"] = "opaque+/="), query);
        Assert.Equal(query with { Cursor = "opaque+/=" }, page.NextQuery);
        Assert.Null(page.PreviousQuery);
    }

    [Theory]
    [InlineData("products", 104)]
    [InlineData("customers", 101)]
    [InlineData("warehouses", 102)]
    [InlineData("employees", 103)]
    public void Lookup_reads_the_pinned_WEB2_list(string plural, int id)
    {
        var item = Assert.Single(ReadPayload.Lookups(Fixture("web2-v1", $"catalog-{plural}-response.json")));
        Assert.Equal(id, item.Id);
        Assert.True(item.IsActive);
    }

    [Fact]
    public void WEB3_queries_use_only_the_feature_filters()
    {
        Assert.Equal("/api/v1/goods-receipts?pageNumber=3&pageSize=25&warehouseId=1&status=Draft&search=P7",
            ReadRoutes.Receipts(new ReceiptQuery(PageNumber: 3, WarehouseId: 1, Status: DocumentStatus.Draft, Search: "P7")));
        Assert.Equal("/api/v1/inventory/balances?pageNumber=1&pageSize=25&warehouseId=1&productId=7&search=Kho",
            ReadRoutes.Balances(new BalanceQuery(WarehouseId: 1, ProductId: 7, Search: "Kho")));
        var from = new DateTimeOffset(2026, 11, 1, 9, 3, 4, TimeSpan.FromHours(7));
        var to = from.AddTicks(11_234_567);
        Assert.Equal("/api/v1/inventory/stock-card?pageNumber=1&pageSize=25&warehouseId=1&productId=7"
            + "&fromUtc=2026-11-01T02%3A03%3A04Z&toUtc=2026-11-01T02%3A03%3A05.1234567Z",
            ReadRoutes.StockCards(new StockCardQuery(1, 7, FromUtc: from, ToUtc: to)));
    }

    [Fact]
    public void Catalog_accepts_native_null_omission_and_keeps_supplied_types_strict()
    {
        using var catalog = JsonDocument.Parse("""{"id":1,"code":"A","name":"Tên","isActive":true}""");
        var item = catalog.RootElement;
        var customer = ReadPayload.Customer(item);
        Assert.Null(customer.Address);
        Assert.Null(customer.Phone);
        Assert.Null(customer.TaxCode);
        Assert.Null(ReadPayload.Warehouse(item).Address);
        Assert.Null(ReadPayload.Employee(item).Phone);
        Assert.Null(ReadPayload.Employee(item).UserId);
        Assert.Null(ReadPayload.Customer(Edit(item, obj => obj["taxCode"] = null)).TaxCode);
        Assert.Null(ReadPayload.Employee(Edit(item, obj => obj["userId"] = null)).UserId);
        Assert.Equal(7, ReadPayload.Employee(Edit(item, obj => obj["userId"] = 7)).UserId);
        Assert.Throws<JsonException>(() => ReadPayload.Customer(Edit(item, obj => obj["address"] = 7)));
        Assert.Throws<JsonException>(() => ReadPayload.Employee(Edit(item, obj => obj["userId"] = "7")));
    }

    [Fact]
    public void WEB3_balance_rejects_inconsistent_null_average_and_zero_stock_value()
    {
        var zero = Fixture("web3-v1", "balances-zero-response.json");
        Assert.Throws<JsonException>(() =>
            ReadPayload.Balances(Edit(zero, obj => obj["items"]![0]!["inventoryValue"] = "0.0001")));
        Assert.Throws<JsonException>(() =>
            ReadPayload.Balances(Edit(zero, obj => obj["items"]![0]!["averageUnitCost"] = "0.00000000")));

        var stocked = Fixture("web3-v1", "balances-response.json");
        Assert.Throws<JsonException>(() =>
            ReadPayload.Balances(Edit(stocked, obj => obj["items"]![0]!["averageUnitCost"] = null)));
    }

    [Theory]
    [InlineData(0, "quantityChange", "0.0000")]
    [InlineData(0, "quantityChange", "-1.0000")]
    [InlineData(0, "valueChange", "-1.0000")]
    [InlineData(1, "quantityChange", "1.0000")]
    [InlineData(1, "valueChange", "1.0000")]
    public void WEB3_stock_card_rejects_invalid_movements(int index, string field, string scalar)
    {
        var card = Fixture("web3-v1", "stock-card-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.StockCards(Edit(card, obj => obj["items"]![index]![field] = scalar)));
    }

    [Fact]
    public void WEB3_balance_rejects_duplicate_warehouse_product_identity()
    {
        var balances = Fixture("web3-v1", "balances-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.Balances(Edit(balances, obj =>
        {
            var items = obj["items"]!.AsArray();
            items.Add(items[0]!.DeepClone());
        })));
    }

    [Theory]
    [InlineData("ledgerId", "9007199254740993")]
    [InlineData("postedAtUtc", "2026-11-01T02:03:03.9999999Z")]
    public void WEB3_stock_card_rejects_duplicate_ledger_identity_or_reversed_chronology(string field, string value)
    {
        var card = Fixture("web3-v1", "stock-card-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.StockCards(Edit(card, obj => obj["items"]![1]![field] = value)));
    }

    [Fact]
    public void WEB3_stock_card_breaks_equal_time_ties_by_ledger_identity()
    {
        var card = Fixture("web3-v1", "stock-card-response.json");
        void MatchInstants(JsonObject obj) => obj["items"]![1]!["postedAtUtc"] = "2026-11-01T02:03:04.0000000Z";

        Assert.Equal(2, ReadPayload.StockCards(Edit(card, MatchInstants)).Items.Count);
        Assert.Throws<JsonException>(() => ReadPayload.StockCards(Edit(card, obj =>
        {
            MatchInstants(obj);
            obj["items"]![1]!["ledgerId"] = "10";
        })));
    }

    [Fact]
    public void WEB3_rejects_oversized_pages_but_allows_inventory_counts_to_change()
    {
        var card = Fixture("web3-v1", "stock-card-response.json");
        Assert.Throws<JsonException>(() => ReadPayload.StockCards(Edit(card, obj => obj["pageSize"] = 1)));
        var countedPage = ReadPayload.StockCards(Edit(card, obj => obj["totalCount"] = "0"));
        Assert.Equal(0L, countedPage.TotalCount);
        Assert.Equal(2, countedPage.Items.Count);
    }

    private static JsonElement Fixture(string corpus, string file)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", corpus, file)));
        return fixture.RootElement.GetProperty("data").Clone();
    }

    private static JsonElement Edit(JsonElement source, Action<JsonObject> mutate)
    {
        var obj = JsonNode.Parse(source.GetRawText())!.AsObject();
        mutate(obj);
        return JsonSerializer.SerializeToElement(obj);
    }
}
