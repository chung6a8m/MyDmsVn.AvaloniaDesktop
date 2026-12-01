using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Contracts.Tests.Harness;

namespace MyDmsVn.Client.Contracts.Tests;

public class AuthRequestTests
{
    private static readonly Uri Origin = new("https://EXAMPLE.test:8443/");
    private static readonly LoginInput Input = new("web2.fixture", "FIXTURE_ONLY_NOT_A_PASSWORD");

    [Theory]
    [InlineData("Login", "login")]
    [InlineData("Refresh", "refresh")]
    [InlineData("Logout", "logout")]
    public async Task UnsafeAuthRequests_UseCanonicalOriginAndCookieHeaders(string action, string path)
    {
        using var request = AuthRequestFactory.Create(Origin, Enum.Parse<AuthAction>(action),
            path == "login" ? Input : null);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://example.test:8443/api/v1/auth/{path}", request.RequestUri!.AbsoluteUri);
        Assert.Equal("https://example.test:8443", Assert.Single(request.Headers.GetValues("Origin")));
        Assert.Equal("XMLHttpRequest", Assert.Single(request.Headers.GetValues("X-Requested-With")));
        if (path == "login")
        {
            var expected = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web2-v1/auth-login-request.json"));
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))));
        }
        else
        {
            using var client = new HttpClient(new ObserveBody());
            using var observed = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal("0", await observed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
    }

    private sealed class ObserveBody : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            byte[] bytes = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(token);
            return new(HttpStatusCode.OK) { Content = new StringContent(bytes.Length.ToString()) };
        }
    }

    [Theory]
    [InlineData("http://example.test")]
    [InlineData("https://user@example.test")]
    [InlineData("https://example.test/untrusted")]
    [InlineData("https://example.test/?q=1")]
    [InlineData("https://example.test/#fragment")]
    public void RefusesNonOriginProfiles(string invalid)
    {
        Assert.Throws<ArgumentException>(() => AuthRequestFactory.Create(new(invalid), AuthAction.Refresh, null));
    }

    [Fact]
    public async Task CookieContainer_DoesNotShareAcrossOriginsOrSessions()
    {
        // Read the server's Set-Cookie attributes as evidence, independent of browser behavior.
        var source = Encoding.UTF8.GetString(FixtureCatalog.Read(
            "src/MyDmsVn.Server.AspNetCoreHost/Features/Auth/AuthController.cs"));
        string name = Regex.Match(source, """const string CookieName = "([^"]+)";""").Groups[1].Value;
        string suffix = Regex.Match(source, """seconds\.ToString\(CultureInfo\.InvariantCulture\) \+ "([^"]+)";""").Groups[1].Value;
        Assert.Equal("__Host-mydmsvn-rt", name);
        Assert.Equal("; Path=/; Secure; HttpOnly; SameSite=Strict", suffix);
        var transport = new ObserveCookie();
        var otherTransport = new ObserveCookie();
        using var session = new HttpClient(new OriginBoundHandler(Origin, transport));
        using var otherSession = new HttpClient(new OriginBoundHandler(Origin, otherTransport));
        Assert.False(transport.AllowAutoRedirect);
        Assert.True(transport.UseCookies);
        transport.CookieContainer.SetCookies(Origin, name + "=synthetic; Max-Age=600" + suffix);
        Assert.Empty(transport.CookieContainer.GetCookieHeader(new("http://example.test:8443")));
        Assert.Empty(transport.CookieContainer.GetCookieHeader(new("https://sub.example.test:8443")));

        using var allowed = AuthRequestFactory.Create(Origin, AuthAction.Refresh, null);
        using var result = await session.SendAsync(allowed, TestContext.Current.CancellationToken);
        Assert.Equal(name + "=synthetic", await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var separate = AuthRequestFactory.Create(Origin, AuthAction.Refresh, null);
        using var isolated = await otherSession.SendAsync(separate, TestContext.Current.CancellationToken);
        Assert.Empty(await isolated.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // CookieContainer itself ignores ports. Both send paths must fence before dispatch.
        var otherPort = new Uri("https://example.test:8444/");
        Assert.Equal(name + "=synthetic", transport.CookieContainer.GetCookieHeader(otherPort));
        using var foreign = AuthRequestFactory.Create(otherPort, AuthAction.Refresh, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.SendAsync(foreign, TestContext.Current.CancellationToken));
        using var foreignSync = AuthRequestFactory.Create(otherPort, AuthAction.Refresh, null);
        Assert.Throws<InvalidOperationException>(() => session.Send(foreignSync, TestContext.Current.CancellationToken));
        Assert.Equal(1, transport.Requests);
    }

    private sealed class ObserveCookie : HttpClientHandler
    {
        public int Requests { get; private set; }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            return new(HttpStatusCode.OK) { Content = new StringContent(CookieContainer.GetCookieHeader(request.RequestUri!)) };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(Send(request, token));
    }
}
