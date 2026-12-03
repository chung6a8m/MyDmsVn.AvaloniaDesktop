using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Tests;

public sealed class ReadTransportTests
{
    [Fact]
    public async Task Product_port_uses_login_session_GET_and_propagates_cancellation()
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var testToken = TestContext.Current.CancellationToken;
        using var handler = new CatalogHandler(stopped);
        using var client = new SessionClient(_ => handler);
        await client.LoginAsync(ConnectionProfile.Create("Test", "https://dev.example"), "synthetic", "inert", testToken);
        IProductReader reader = client;
        var page = await reader.ListProductsAsync(new CatalogQuery("cái +", PageNumber: 2), testToken);
        Assert.Equal(7, Assert.Single(page.Items).Id);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(26L, page.TotalCount);

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        var request = reader.ListProductsAsync(new CatalogQuery("cancel"), cancellation.Token);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), testToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await request);
    }

    [Theory]
    [InlineData("products")]
    [InlineData("customers")]
    [InlineData("warehouses")]
    [InlineData("employees")]
    [InlineData("sales-receipts")]
    [InlineData("goods-receipts")]
    public async Task Detail_rejects_a_valid_response_for_another_entity(string entity)
    {
        const int requestedId = 7;
        const string catalog = """{"data":{"id":8,"code":"A","name":"Tên","isActive":true}}""";
        switch (entity)
        {
            case "products":
                await AssertInvalidReadAsync("/api/v1/catalog/products/7",
                    """{"data":{"id":8,"code":"A","name":"Tên","isActive":true,"unit":"cái"}}""",
                    (api, token) => api.GetProductAsync(requestedId, token));
                break;
            case "customers":
                await AssertInvalidReadAsync("/api/v1/catalog/customers/7", catalog,
                    (api, token) => api.GetCustomerAsync(requestedId, token));
                break;
            case "warehouses":
                await AssertInvalidReadAsync("/api/v1/catalog/warehouses/7", catalog,
                    (api, token) => api.GetWarehouseAsync(requestedId, token));
                break;
            case "employees":
                await AssertInvalidReadAsync("/api/v1/catalog/employees/7", catalog,
                    (api, token) => api.GetEmployeeAsync(requestedId, token));
                break;
            case "sales-receipts":
                await AssertInvalidReadAsync("/api/v1/sales-receipts/7", FixtureJson("web2-v1", "sales-get-draft-response.json"),
                    (api, token) => api.GetSaleAsync(requestedId, token));
                break;
            case "goods-receipts":
                await AssertInvalidReadAsync("/api/v1/goods-receipts/7", FixtureJson("web3-v1", "receipt-get-draft-response.json"),
                    (api, token) => api.GetReceiptAsync(requestedId, token));
                break;
        }
    }

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(2, 3, 1)]
    [InlineData(2, 2, 3)]
    public Task Catalog_rejects_wrong_page_metadata_or_too_many_rows(int pageNumber, int pageSize, int count)
    {
        string payload = JsonSerializer.Serialize(new
        {
            data = new
            {
                pageNumber,
                pageSize,
                totalCount = 10,
                items = Enumerable.Range(1, count).Select(id => new { id, code = $"P{id}", name = "Tên", isActive = true, unit = "cái" })
            }
        });
        return AssertInvalidReadAsync("/api/v1/catalog/products?pageNumber=2&pageSize=2", payload,
            (api, token) => api.ListProductsAsync(new CatalogQuery(PageNumber: 2, PageSize: 2), token));
    }

    [Fact]
    public async Task Receipt_list_sends_offset_and_filters_and_reads_the_full_document_rows()
    {
        const string route = "/api/v1/goods-receipts?pageNumber=2&pageSize=25&warehouseId=1&status=Draft&search=P7";
        var payload = JsonNode.Parse(FixtureJson("web3-v1", "receipt-list-response.json"))!;
        payload["data"]!["pageNumber"] = 2;
        payload["data"]!["totalCount"] = "26";
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, path) =>
            Task.FromResult(path == route ? SessionClientTests.Json(payload.ToJsonString()) : SessionClientTests.Default(path)), requests));
        var token = TestContext.Current.CancellationToken;
        await client.LoginAsync(ConnectionProfile.Create("Test", "https://dev.example"), "synthetic", "inert", token);
        requests.Clear();

        var page = await client.ListReceiptsAsync(new ReceiptQuery(PageNumber: 2, WarehouseId: 1,
            Status: DocumentStatus.Draft, Search: "P7"), token);

        var sent = Assert.Single(requests);
        Assert.Equal("GET", sent.Method);
        Assert.Equal(route, sent.Path);
        Assert.Null(sent.Body);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(26, page.TotalCount);
        var receipt = Assert.Single(page.Items);
        Assert.Equal("AAAAAAAAAAI=", receipt.Version);
        Assert.Equal(new[] { 8, 7 }, receipt.Lines.Select(line => line.ProductId));
        Assert.Equal(12.3456m, receipt.Lines[1].UnitCost);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task WEB3_rejects_metadata_for_a_different_offset_request(int pageNumber, int pageSize)
    {
        string Page(string file)
        {
            var payload = JsonNode.Parse(FixtureJson("web3-v1", file))!;
            payload["data"]!["pageNumber"] = pageNumber;
            payload["data"]!["pageSize"] = pageSize;
            return payload.ToJsonString();
        }

        await AssertInvalidReadAsync("/api/v1/goods-receipts?pageNumber=2&pageSize=2", Page("receipt-list-response.json"),
            (api, token) => api.ListReceiptsAsync(new ReceiptQuery(PageNumber: 2, PageSize: 2), token));
        await AssertInvalidReadAsync("/api/v1/inventory/balances?pageNumber=2&pageSize=2", Page("balances-response.json"),
            (api, token) => api.ListBalancesAsync(new BalanceQuery(PageNumber: 2, PageSize: 2), token));
        await AssertInvalidReadAsync("/api/v1/inventory/stock-card?pageNumber=2&pageSize=2&warehouseId=1&productId=7",
            Page("stock-card-response.json"),
            (api, token) => api.ListStockCardAsync(new StockCardQuery(1, 7, PageNumber: 2, PageSize: 2), token));
    }

    [Fact]
    public async Task Inventory_balances_preserves_server_values_and_int64_count_for_filtered_offset_GET()
    {
        const string route = "/api/v1/inventory/balances?pageNumber=2&pageSize=200&warehouseId=1&productId=7&search=Kho%20%2B";
        var payload = JsonNode.Parse(FixtureJson("web3-v1", "balances-response.json"))!;
        payload["data"]!["pageNumber"] = 2;
        payload["data"]!["pageSize"] = 200;
        payload["data"]!["totalCount"] = "9223372036854775807";
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, path) => Task.FromResult(
            path == route ? SessionClientTests.Json(payload.ToJsonString()) : SessionClientTests.Default(path)), requests));
        var token = TestContext.Current.CancellationToken;
        await client.LoginAsync(ConnectionProfile.Create("Test", "https://dev.example"), "synthetic", "inert", token);
        requests.Clear();

        var page = await client.ListBalancesAsync(new BalanceQuery(2, 200, 1, 7, "Kho +"), token);

        var sent = Assert.Single(requests);
        Assert.Equal("GET", sent.Method);
        Assert.Equal(route, sent.Path);
        Assert.Equal("token-a", sent.Bearer);
        Assert.Null(sent.Body);
        Assert.Equal(long.MaxValue, page.TotalCount);
        var balance = Assert.Single(page.Items);
        Assert.Equal((16.0000m, 240.0000m, 15.00000000m), (balance.Quantity, balance.InventoryValue, balance.AverageUnitCost));
        Assert.False(balance.Product.IsActive);
    }

    [Theory]
    [InlineData("warehouseId", 2)]
    [InlineData("productId", 8)]
    public Task Inventory_balances_rejects_a_row_from_outside_the_requested_scope(string field, int value)
    {
        var payload = JsonNode.Parse(FixtureJson("web3-v1", "balances-response.json"))!;
        payload["data"]!["items"]![0]![field] = value;
        return AssertInvalidReadAsync("/api/v1/inventory/balances?pageNumber=1&pageSize=25&warehouseId=1&productId=7",
            payload.ToJsonString(), (api, token) => api.ListBalancesAsync(new BalanceQuery(WarehouseId: 1, ProductId: 7), token));
    }

    [Theory]
    [InlineData("warehouseId", 2)]
    [InlineData("productId", 8)]
    public Task Inventory_stock_card_rejects_a_row_from_outside_the_requested_scope(string field, int value)
    {
        var payload = JsonNode.Parse(FixtureJson("web3-v1", "stock-card-response.json"))!;
        payload["data"]!["items"]![0]![field] = value;
        return AssertInvalidReadAsync("/api/v1/inventory/stock-card?pageNumber=1&pageSize=25&warehouseId=1&productId=7",
            payload.ToJsonString(), (api, token) => api.ListStockCardAsync(new StockCardQuery(1, 7), token));
    }

    [Theory]
    [InlineData(0, "2026-11-01T02:03:03.9999999Z")]
    [InlineData(1, "2026-11-01T02:03:05.1234568Z")]
    public Task Inventory_stock_card_rejects_a_movement_one_tick_outside_the_inclusive_window(int row, string instant)
    {
        var payload = JsonNode.Parse(FixtureJson("web3-v1", "stock-card-response.json"))!;
        payload["data"]!["items"]![row]!["postedAtUtc"] = instant;
        return AssertInvalidReadAsync("/api/v1/inventory/stock-card?pageNumber=1&pageSize=25&warehouseId=1&productId=7"
            + "&fromUtc=2026-11-01T02%3A03%3A04Z&toUtc=2026-11-01T02%3A03%3A05.1234567Z",
            payload.ToJsonString(), (api, token) => api.ListStockCardAsync(CardWindow(), token));
    }

    [Fact]
    public async Task Inventory_stock_card_preserves_window_boundaries_and_honors_server_denial_after_admission()
    {
        const string route = "/api/v1/inventory/stock-card?pageNumber=1&pageSize=25&warehouseId=1&productId=7"
            + "&fromUtc=2026-11-01T02%3A03%3A04Z&toUtc=2026-11-01T02%3A03%3A05.1234567Z";
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        var denied = false;
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, path) => Task.FromResult(path switch
        {
            route when denied => SessionClientTests.Json("""{"error":{"code":"Auth.Forbidden","message":"Denied","details":[]}}""",
                HttpStatusCode.Forbidden),
            route => SessionClientTests.Json(FixtureJson("web3-v1", "stock-card-response.json")),
            _ => SessionClientTests.Default(path)
        }), requests));
        var token = TestContext.Current.CancellationToken;
        var snapshot = await client.LoginAsync(ConnectionProfile.Create("Test", "https://dev.example"), "synthetic", "inert", token);
        Assert.True(snapshot.Capabilities["inventory-stock-card"].CanRead);
        requests.Clear();

        var page = await client.ListStockCardAsync(CardWindow(), token);
        Assert.Collection(page.Items,
            row => Assert.Equal(("2026-11-01T02:03:04Z", 20m), (row.PostedAtUtc, row.QuantityChange)),
            row => Assert.Equal(("2026-11-01T02:03:05.1234567Z", -4m), (row.PostedAtUtc, row.QuantityChange)));
        denied = true;
        var error = await Assert.ThrowsAsync<ClientApiException>(() => client.ListStockCardAsync(CardWindow(), token));
        Assert.Equal(ApiFailure.Forbidden, error.Failure);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, request => Assert.Equal(("GET", route), (request.Method, request.Path)));
    }

    private static StockCardQuery CardWindow()
    {
        var from = new DateTimeOffset(2026, 11, 1, 9, 3, 4, TimeSpan.FromHours(7));
        return new StockCardQuery(1, 7, FromUtc: from, ToUtc: from.AddTicks(11_234_567));
    }

    [Fact]
    public Task Sales_rejects_more_rows_than_the_keyset_request_allows()
    {
        var payload = JsonNode.Parse(FixtureJson("web2-v1", "sales-list-response.json"))!;
        var items = payload["data"]!["items"]!.AsArray();
        var another = items[0]!.DeepClone();
        another["saleId"] = "8";
        items.Add(another);
        return AssertInvalidReadAsync("/api/v1/sales-receipts?pageSize=1&cursor=a%2B%2F%3D", payload.ToJsonString(),
            (api, token) => api.ListSalesAsync(new SalesQuery(PageSize: 1, Cursor: "a+/="), token));
    }

    [Fact]
    public Task Catalog_lookup_rejects_more_rows_than_its_limit()
    {
        string payload = """
            {"data":[{"id":7,"code":"A","name":"Tên A","isActive":true},{"id":8,"code":"B","name":"Tên B","isActive":true}]}
            """;
        return AssertInvalidReadAsync("/api/v1/catalog/products/lookup?limit=1", payload,
            (api, token) => api.LookupAsync(CatalogKind.Products, new LookupQuery(Limit: 1), token));
    }

    private static async Task AssertInvalidReadAsync(
        string expectedPath, string payload, Func<IReadApi, CancellationToken, Task> read)
    {
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, path) => Task.FromResult(
            path == expectedPath ? SessionClientTests.Json(payload) : SessionClientTests.Default(path)), requests));
        var token = TestContext.Current.CancellationToken;
        await client.LoginAsync(ConnectionProfile.Create("Test", "https://dev.example"), "synthetic", "inert", token);
        var error = await Assert.ThrowsAsync<ClientApiException>(() => read(client, token));
        Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
        Assert.Single(requests, request => request.Method == "GET" && request.Path == expectedPath);
    }

    private static string FixtureJson(string corpus, string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", corpus, file));

    private sealed class CatalogHandler(TaskCompletionSource stopped) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath == "/api/v1/auth/login")
                return Fixture("auth-token-response.json");
            if (request.RequestUri.AbsolutePath == "/api/v1/auth/me")
                return Fixture("auth-me-response.json");
            if (request.RequestUri.AbsolutePath == "/api/v1/auth/capabilities")
                return Result("""{"data":{"read":true}}""");
            if (request.RequestUri.AbsolutePath == "/api/v1/auth/logout")
                return Fixture("auth-logout-response.json");

            Assert.Equal("https://dev.example", request.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/v1/catalog/products", request.RequestUri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Content);
            Assert.Equal("FIXTURE_ONLY_NOT_A_JWT", request.Headers.Authorization?.Parameter);

            if (request.RequestUri.Query.Contains("search=cancel", StringComparison.Ordinal))
            {
                stopped.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            Assert.Equal("?pageNumber=2&pageSize=25&search=c%C3%A1i%20%2B", request.RequestUri.Query);
            return Result("""
                {"data":{"pageNumber":2,"pageSize":25,"totalCount":26,
                "items":[{"id":7,"code":"P7","name":"Sản phẩm","unit":"cái","isActive":true}]}}
                """);
        }

        private static HttpResponseMessage Fixture(string file) =>
            Result(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "web2-v1", file)));

        private static HttpResponseMessage Result(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
