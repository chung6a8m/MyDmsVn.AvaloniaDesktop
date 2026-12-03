using System.Globalization;
using System.Text.Json;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Session;
using static MyDmsVn.Client.Api.Serialization.StrictJson;

namespace MyDmsVn.Client.Api.Serialization;

internal static class AuthCodec
{
    internal static JsonElement Data(JsonElement envelope)
    {
        Object(envelope, "data");
        return Required(envelope, "data");
    }

    internal static ClientApiError Error(JsonElement envelope)
    {
        Object(envelope, "error");
        var error = Required(envelope, "error");
        Object(error, "code", "message", "details", "correlationId");

        var code = String(error, "code");
        if (code.Length is 0 or > 128 ||
            !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new JsonException("Invalid error code.");

        var message = ErrorText(error, "message");
        var correlationId = OptionalNonNullString(error, "correlationId");
        if (correlationId is not null &&
            (correlationId.Length is 0 or > 128 ||
            !correlationId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw new JsonException("Invalid correlation ID.");

        var details = Required(error, "details");
        if (details.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected error details array.");

        var parsedDetails = new List<ClientApiErrorDetail>(details.GetArrayLength());
        foreach (var detail in details.EnumerateArray())
        {
            Object(detail, "code", "message", "field");
            parsedDetails.Add(new ClientApiErrorDetail(ErrorText(detail, "code"), ErrorText(detail, "message"),
                OptionalNonNullString(detail, "field")));
        }

        return new ClientApiError(code, message, parsedDetails, correlationId);
    }

    private static string ErrorText(JsonElement error, string property)
    {
        var value = String(error, property);
        if (string.IsNullOrWhiteSpace(value))
            throw new JsonException("Expected nonblank error text.");
        return value;
    }

    internal static AuthenticatedSession Authentication(JsonElement data)
    {
        Object(data, "accessToken", "expiresAtUtc", "user");
        var token = String(data, "accessToken");
        var credentials = token.TrimEnd('=');
        if (credentials.Length == 0 ||
            !credentials.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/'))
            throw new JsonException("Invalid bearer credentials.");

        if (!DateTimeOffset.TryParseExact(String(data, "expiresAtUtc"), "yyyy-MM-dd'T'HH:mm:ss'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expiresAtUtc))
            throw new JsonException("Invalid access token expiry.");

        return new AuthenticatedSession(token, expiresAtUtc, Identity(Required(data, "user")));
    }

    internal static string Token(JsonElement data) => Authentication(data).AccessToken;

    internal static bool Logout(JsonElement data)
    {
        Object(data);
        return true;
    }

    internal static SessionIdentity Identity(JsonElement data)
    {
        Object(data, "userId", "username", "displayName");
        var username = String(data, "username");
        if (string.IsNullOrWhiteSpace(username))
            throw new JsonException("Invalid username.");
        return new SessionIdentity(PositiveInt32(data, "userId"), username, String(data, "displayName"));
    }

    internal static SessionCapabilities ReceiptCapabilities(JsonElement data)
    {
        Object(data, "read", "write", "post");
        return new SessionCapabilities(Boolean(data, "read"), Boolean(data, "write"), Boolean(data, "post"));
    }

    internal static SessionCapabilities Capabilities(JsonElement data)
    {
        Object(data, "read", "write", "post");
        return new SessionCapabilities(Boolean(data, "read"), OptionalBoolean(data, "write"), OptionalBoolean(data, "post"));
    }
}

internal sealed class AuthenticatedSession(string accessToken, DateTimeOffset expiresAtUtc, SessionIdentity identity)
{
    internal string AccessToken { get; } = accessToken;
    internal DateTimeOffset ExpiresAtUtc { get; } = expiresAtUtc;
    internal SessionIdentity Identity { get; } = identity;
}
