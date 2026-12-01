using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal abstract record DocumentPayload;
internal sealed record SalesPayload(SalesDocumentWire Document) : DocumentPayload;
internal sealed record ReceiptPayload(ReceiptDocumentWire Document) : DocumentPayload;
internal sealed record PostPayload(string ExpectedVersion) : DocumentPayload;
internal sealed record DocumentIntent(string Kind, string Method, string RouteScope, long? TargetId, DocumentPayload Payload);

internal static class CanonicalIntent
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private sealed record RawIntent(
        [property: JsonRequired] string OperationKind,
        [property: JsonRequired] string Method,
        [property: JsonRequired] string RouteScope,
        [property: JsonRequired] string? RequestTargetId,
        [property: JsonRequired] JsonElement Body);

    public static DocumentIntent Decode(JsonElement input)
    {
        // Keep the original spelling until strict deserialization checks decoded member names.
        var raw = WireCodec.Decode<RawIntent>(Utf8.GetBytes(input.GetRawText()));
        string kind = raw.OperationKind;
        long? targetId = null;
        if (raw.RequestTargetId is string target)
        {
            if (!long.TryParse(target, NumberStyles.None, Invariant, out var id) || id.ToString(Invariant) != target)
                throw new JsonException("Noncanonical document target.");
            targetId = id;
        }
        if (!OperationScopes.Documents.TryGetValue(kind, out var scope)
            || !scope.Matches(raw.Method, raw.RouteScope, targetId))
            throw new JsonException("Invalid document identity.");

        var body = JsonObject.Create(raw.Body) ?? throw new JsonException("Missing intent body.");
        if (body.ContainsKey("expectedVersion") != scope.RequiresTarget)
            throw new JsonException("Unexpected or missing expectedVersion.");
        // Historical WEB4 accepts equivalent Sales Base64 spellings before hashing.
        if (kind.StartsWith("Sales.", StringComparison.Ordinal) && scope.RequiresTarget)
            body["expectedVersion"] = Version((string?)body["expectedVersion"], allowAlias: true);

        DocumentPayload payload = kind switch
        {
            "Sales.Post" or "Receipt.Post" when body.Count == 1 =>
                new PostPayload(Version((string?)body["expectedVersion"], allowAlias: false)),
            "Sales.Create" or "Sales.Update" => new SalesPayload(WireCodec.DecodeSales(JsonSerializer.SerializeToUtf8Bytes(body))),
            "Receipt.Create" or "Receipt.Update" => new ReceiptPayload(WireCodec.DecodeReceipt(JsonSerializer.SerializeToUtf8Bytes(body))),
            _ => throw new ArgumentException("Unknown operation or unexpected post body.")
        };
        return new(kind, raw.Method, raw.RouteScope, targetId, payload);
    }

    public static string Hash(DocumentIntent intent) =>
        Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(Encode(intent))));

    public static string Encode(DocumentIntent intent)
    {
        if (!OperationScopes.Documents.TryGetValue(intent.Kind, out var scope) ||
            !scope.Matches(intent.Method, intent.RouteScope, intent.TargetId))
            throw new ArgumentException("Invalid document identity.");

        var body = (intent.Kind, intent.Payload) switch
        {
            ("Sales.Create" or "Sales.Update", SalesPayload sale) when scope.RequiresTarget == (sale.Document.ExpectedVersion != null) =>
                JsonNode.Parse(WireCodec.Encode(WireCodec.ValidateShape(sale.Document with {
                    ExpectedVersion = sale.Document.ExpectedVersion is string token ? Version(token, true) : null
                })))!.AsObject(),
            ("Receipt.Create" or "Receipt.Update", ReceiptPayload receipt) when scope.RequiresTarget == (receipt.Document.ExpectedVersion != null) =>
                JsonNode.Parse(WireCodec.Encode(WireCodec.ValidateShape(receipt.Document)))!.AsObject(),
            ("Sales.Post" or "Receipt.Post", PostPayload post) => new JsonObject { ["expectedVersion"] = Version(post.ExpectedVersion, intent.Kind == "Sales.Post") },
            _ => throw new ArgumentException("Payload does not match document kind.")
        };
        if (intent.Payload is not PostPayload && !body.ContainsKey("note"))
            body["note"] = null;

        var canonical = JsonSerializer.SerializeToElement(new {
            body, contract = "web4-v1", method = intent.Method, operationKind = intent.Kind,
            requestTargetId = intent.TargetId?.ToString(Invariant), routeScope = intent.RouteScope
        });
        var result = new StringBuilder();
        AppendJson(result, canonical);
        return result.ToString();
    }

    private static string Version(string? token, bool allowAlias)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (token is null || token.Length > 128 || !Convert.TryFromBase64String(token, bytes, out int length) || length != 8)
            throw new JsonException("Expected eight rowversion bytes.");
        var canonical = Convert.ToBase64String(bytes);
        if (!allowAlias && token != canonical)
            throw new JsonException("Noncanonical rowversion.");
        return canonical;
    }

    // WEB4 keeps non-ASCII text literal, escapes controls and sorts object keys only.
    private static void AppendJson(StringBuilder result, JsonElement node)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                result.Append('{');
                var first = true;
                foreach (var property in node.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!first) result.Append(',');
                    first = false;
                    AppendString(result, property.Name);
                    result.Append(':');
                    AppendJson(result, property.Value);
                }
                result.Append('}');
                break;
            case JsonValueKind.Array:
                result.Append('[');
                for (var i = 0; i < node.GetArrayLength(); i++)
                {
                    if (i != 0) result.Append(',');
                    AppendJson(result, node[i]);
                }
                result.Append(']');
                break;
            case JsonValueKind.String:
                AppendString(result, node.GetString()!);
                break;
            default:
                result.Append(node.GetRawText());
                break;
        }
    }

    private static void AppendString(StringBuilder result, string value)
    {
        result.Append('"');
        foreach (var c in value)
            result.Append(c switch {
                '"' => "\\\"", '\\' => "\\\\", '\b' => "\\b", '\f' => "\\f",
                '\n' => "\\n", '\r' => "\\r", '\t' => "\\t",
                < ' ' => "\\u" + ((int)c).ToString("x4", Invariant), _ => c.ToString()
            });
        result.Append('"');
    }

    public static string HashCatalog(string kind, int? target, IReadOnlyList<object?> fields)
    {
        if (!kind.StartsWith("Catalog.", StringComparison.Ordinal) || !OperationScopes.Master.TryGetValue(kind, out var scope) ||
            target is <= 0 || scope.RequiresTarget != target.HasValue)
            throw new ArgumentException("Invalid Catalog operation identity.");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8);
        try
        {
            writer.Write("master-write-v1");
            writer.Write(kind);
            WriteField(writer, target);
            foreach (var field in fields)
                WriteField(writer, field);
            return Convert.ToHexStringLower(SHA256.HashData(stream.GetBuffer().AsSpan(0, checked((int)stream.Length))));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
        }
    }

    private static void WriteField(BinaryWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.Write((byte)0); break;
            case string text: writer.Write((byte)1); writer.Write(text); break;
            case int integer: writer.Write((byte)2); writer.Write(integer); break;
            case bool flag: writer.Write((byte)3); writer.Write(flag); break;
            case long integer: writer.Write((byte)4); writer.Write(integer); break;
            default: throw new ArgumentException("Unsupported Catalog field type.");
        }
    }
}
