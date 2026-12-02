using System.Net;
using System.Text;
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
