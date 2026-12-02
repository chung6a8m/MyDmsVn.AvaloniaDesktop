using System.Text.Json;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Session;
using Xunit;

namespace MyDmsVn.Client.Api.Tests;

public class AuthCodecTests
{
    [Fact]
    public void TokenAndMeAgreeWithPinnedIdentity()
    {
        using var token = ParseFixture("web2-v1", "auth-token-response.json");
        using var me = ParseFixture("web2-v1", "auth-me-response.json");
        var authenticated = AuthCodec.Authentication(AuthCodec.Data(token.RootElement));
        Assert.Equal("FIXTURE_ONLY_NOT_A_JWT", authenticated.AccessToken);
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 3, 10, 0, TimeSpan.Zero), authenticated.ExpiresAtUtc);
        var identity = new SessionIdentity(int.MaxValue, "web2.fixture", "Nguyễn Văn An");
        Assert.Equal(identity, authenticated.Identity);
        Assert.Equal(identity, AuthCodec.Identity(AuthCodec.Data(me.RootElement)));
    }

    [Theory]
    [InlineData("web2-v1", "auth-capabilities-response.json", false, true, true)]
    [InlineData("web3-v1", "capabilities-receipts-response.json", false, true, true)]
    [InlineData("web3-v1", "capabilities-balances-response.json", true, false, false)]
    [InlineData("web3-v1", "capabilities-stock-card-response.json", false, false, false)]
    public void CapabilityDoesNotInferPermissions(string corpus, string file, bool read, bool write, bool post)
    {
        using var fixture = ParseFixture(corpus, file);
        Assert.Equal(new SessionCapabilities(read, write, post),
            AuthCodec.Capabilities(AuthCodec.Data(fixture.RootElement)));
    }

    [Theory]
    [InlineData("""{"read":false,"write":null,"post":null}""")]
    [InlineData("""{"read":false}""")]
    public void AbsentOrNullWriteAndPostDenyPermission(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Equal(new SessionCapabilities(false, false, false), AuthCodec.Capabilities(fixture.RootElement));
    }

    [Theory]
    [InlineData("""{"read":false,"write":"true"}""")]
    [InlineData("""{"read":false,"read":true}""")]
    [InlineData("""{"read":false,"Write":true}""")]
    [InlineData("""{"read":false,"":true}""")]
    [InlineData("""{"write":true}""")]
    [InlineData("""{"read":null}""")]
    public void InvalidCapabilitiesAreRejected(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Throws<JsonException>(() => AuthCodec.Capabilities(fixture.RootElement));
    }

    [Theory]
    [InlineData("""{"userId":"42","username":"user","displayName":"User"}""")]
    [InlineData("""{"userId":42.0,"username":"user","displayName":"User"}""")]
    [InlineData("""{"userId":2147483648,"username":"user","displayName":"User"}""")]
    [InlineData("""{"userId":0,"username":"user","displayName":"User"}""")]
    [InlineData("""{"userId":42,"username":"user"}""")]
    public void InvalidIdentityIsRejected(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Throws<JsonException>(() => AuthCodec.Identity(fixture.RootElement));
    }

    [Theory]
    [InlineData("two tokens", "2026-10-31T03:10:00Z")]
    [InlineData("", "2026-10-31T03:10:00Z")]
    [InlineData("token", "2026-10-31T03:10:00+00:00")]
    [InlineData("token", "2026-10-31T03:10:00.000Z")]
    [InlineData("token", "2026-02-29T03:10:00Z")]
    public void InvalidTokenOrExpiryIsRejected(string token, string expiresAtUtc)
    {
        using var response = JsonDocument.Parse($$"""
            {"accessToken":{{JsonSerializer.Serialize(token)}},"expiresAtUtc":{{JsonSerializer.Serialize(expiresAtUtc)}},
            "user":{"userId":42,"username":"user","displayName":"User"}
            }
            """);
        Assert.Throws<JsonException>(() => AuthCodec.Authentication(response.RootElement));
    }

    [Theory]
    [InlineData("""{"data":{},"error":{"code":"Auth.Unauthorized"}}""")]
    [InlineData("""{"data":{},"data":{}}""")]
    [InlineData("""{"data":null}""")]
    [InlineData("""{"Data":{}}""")]
    [InlineData("""[]""")]
    public void InvalidSuccessEnvelopeIsRejected(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Throws<JsonException>(() => AuthCodec.Data(fixture.RootElement));
    }

    [Theory]
    [InlineData("web2-v1", "error-400.json", "ValidationError")]
    [InlineData("web2-v1", "error-401-invalid-credentials.json", "Auth.InvalidCredentials")]
    [InlineData("web3-v1", "error-429-auth-rate-limited.json", "Auth.RateLimited")]
    public void ErrorEnvelopeReturnsOnlyTheStructuredCode(string corpus, string file, string expected)
    {
        using var fixture = ParseFixture(corpus, file);
        Assert.Equal(expected, AuthCodec.ErrorCode(fixture.RootElement));
    }

    [Theory]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found","code":"Other"}}""")]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found","details":[{"code":true,"message":"Failed"}]}}""")]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found"},"data":{}}""")]
    public void InvalidErrorEnvelopeIsRejected(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Throws<JsonException>(() => AuthCodec.ErrorCode(fixture.RootElement));
    }

    [Fact]
    public void LogoutRequiresThePinnedEmptyObject()
    {
        using var fixture = ParseFixture("web2-v1", "auth-logout-response.json");
        Assert.True(AuthCodec.Logout(AuthCodec.Data(fixture.RootElement)));
        using var invalid = JsonDocument.Parse("""{"data":{"revoked":true}}""");
        Assert.Throws<JsonException>(() => AuthCodec.Logout(AuthCodec.Data(invalid.RootElement)));
    }

    private static JsonDocument ParseFixture(string corpus, string file) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", corpus, file)));
}
