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

    [Fact]
    public void Web2ValidationRetainsOrderedDetailsIncludingFieldlessIssue()
    {
        using var fixture = ParseFixture("web2-v1", "error-400.json");
        var error = AuthCodec.Error(fixture.RootElement);

        Assert.Equal("ValidationError", error.Code);
        Assert.Equal("The request is invalid.", error.Message);
        Assert.Equal("web2-fixture-400", error.CorrelationId);
        Assert.Collection(error.Details,
            fieldIssue =>
            {
                Assert.Equal("Validation.PrecisionScale", fieldIssue.Code);
                Assert.Equal("Quantity must be positive and fit decimal(18,4).", fieldIssue.Message);
                Assert.Equal("lines[1].qty", fieldIssue.Field);
            },
            fieldlessIssue =>
            {
                Assert.Equal("SalesReceipt.AggregateOutOfRange", fieldlessIssue.Code);
                Assert.Equal("Document total exceeds the supported range.", fieldlessIssue.Message);
                Assert.Null(fieldlessIssue.Field);
            });

        var exception = new ClientApiException(ApiFailure.Application, httpStatus: 400, error: error);
        Assert.Same(error, exception.Error);
        Assert.Equal(error.Code, exception.Code);
        Assert.DoesNotContain(error.Message, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(error.Details[0].Message, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(error.CorrelationId!, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Web3ValuationErrorRetainsItsFieldlessIssue()
    {
        using var fixture = ParseFixture("web3-v1", "error-400-valuation-post.json");
        var error = AuthCodec.Error(fixture.RootElement);

        Assert.Equal("ValidationError", error.Code);
        Assert.Equal("The request is invalid.", error.Message);
        Assert.Equal("WEB3_FIXTURE_ONLY", error.CorrelationId);
        var detail = Assert.Single(error.Details);
        Assert.Equal("GoodsReceipt.ValuationOutOfRange", detail.Code);
        Assert.Equal("Receipt value or resulting stock exceeds the supported range.", detail.Message);
        Assert.Null(detail.Field);
    }

    [Theory]
    [InlineData("web2-v1", "error-401-invalid-credentials.json", "Auth.InvalidCredentials",
        "The username or password is invalid.", "web2-fixture-401-invalid-credentials")]
    [InlineData("web3-v1", "error-429-auth-rate-limited.json", "Auth.RateLimited",
        "Too many authentication attempts. Try again later.", "WEB3_FIXTURE_ONLY")]
    [InlineData("web5-resolution-v1", "error-operation-unavailable.json", "Operation.Unavailable",
        "The operation cannot be resolved.", "web4-corpus-001")]
    public void GoldenErrorsRetainMessageEmptyDetailsAndCorrelation(
        string corpus, string file, string code, string message, string correlationId)
    {
        using var fixture = ParseFixture(corpus, file);
        var error = AuthCodec.Error(fixture.RootElement);

        Assert.Equal(code, error.Code);
        Assert.Equal(message, error.Message);
        Assert.Equal(correlationId, error.CorrelationId);
        Assert.Empty(error.Details);
    }

    [Fact]
    public void CorrelationMayBeOmittedOrUseUpTo128AllowedAsciiCharacters()
    {
        using var withoutCorrelation = JsonDocument.Parse("""{"error":{"code":"NotFound","message":"Missing","details":[]}}""");
        Assert.Null(AuthCodec.Error(withoutCorrelation.RootElement).CorrelationId);
        var correlation = "Ab_9-" + new string('Z', 123);
        using var withCorrelation = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            error = new { code = "NotFound", message = "Missing", details = Array.Empty<object>(), correlationId = correlation }
        }));
        Assert.Equal(correlation, AuthCodec.Error(withCorrelation.RootElement).CorrelationId);
    }

    [Theory]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found","details":[],"code":"Other"}}""")]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found","details":[{"code":true,"message":"Failed"}]}}""")]
    [InlineData("""{"error":{"code":"Auth.Forbidden","message":"Found","details":[]},"data":{}}""")]
    [InlineData("""{"error":{"code":"Operation.Unavailable","message":"Unavailable"}}""")]
    [InlineData("""{"error":{"code":"Operation.Unavailable","message":"Unavailable","details":null}}""")]
    [InlineData("""{"error":{"code":"Operation.Unavailable","message":"Unavailable","details":{}}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[{"code":"Required","message":"Missing","field":null}]}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[],"correlationId":null}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[],"correlationId":""}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[],"correlationId":"bad.token"}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[],"correlationId":"không"}}""")]
    [InlineData("""{"error":{"code":"Operation.Unavailable","message":" ","details":[]}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[{"code":" ","message":"Missing"}]}}""")]
    [InlineData("""{"error":{"code":"ValidationError","message":"Invalid","details":[{"code":"Required","message":""}]}}""")]
    public void InvalidErrorEnvelopeIsRejected(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        Assert.Throws<JsonException>(() => AuthCodec.Error(fixture.RootElement));
    }

    [Fact]
    public void CorrelationOf129CharactersIsRejected()
    {
        using var fixture = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            error = new { code = "Forbidden", message = "Forbidden", details = Array.Empty<object>(), correlationId = new string('a', 129) }
        }));
        Assert.Throws<JsonException>(() => AuthCodec.Error(fixture.RootElement));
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
