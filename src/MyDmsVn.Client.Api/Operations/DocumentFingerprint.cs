using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyDmsVn.Client.Api.Operations;

internal static class DocumentFingerprint
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly JsonSerializerOptions FingerprintJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static string Compute<T>(T body, string kind, string method, string route, long? targetId)
    {
        // WEB5 uses the WEB4 canonical document fingerprint. In that form a missing
        // note is always JSON null, while Create has no expectedVersion member.
        var canonical = JsonSerializer.SerializeToElement(new
        {
            body,
            contract = "web4-v1",
            method,
            operationKind = kind,
            requestTargetId = targetId?.ToString(Invariant),
            routeScope = route
        }, FingerprintJson);

        return Hash(canonical);
    }

    private static string Hash(JsonElement value)
    {
        using var stream = new MemoryStream();
        try
        {
            using (var writer = new StreamWriter(stream, Utf8, leaveOpen: true))
                AppendCanonicalJson(writer, value);
            return Convert.ToHexStringLower(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }
    }

    // Port of the pinned WEB4 conformance harness. Array order stays fixed,
    // object keys sort ordinally and non-ASCII text stays literal.
    private static void AppendCanonicalJson(TextWriter writer, JsonElement item)
    {
        switch (item.ValueKind)
        {
            case JsonValueKind.Object:
                writer.Write('{');
                bool first = true;
                foreach (var property in item.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    if (!first)
                        writer.Write(',');
                    first = false;
                    AppendString(writer, property.Name);
                    writer.Write(':');
                    AppendCanonicalJson(writer, property.Value);
                }
                writer.Write('}');
                break;
            case JsonValueKind.Array:
                writer.Write('[');
                for (int index = 0; index < item.GetArrayLength(); index++)
                {
                    if (index != 0)
                        writer.Write(',');
                    AppendCanonicalJson(writer, item[index]);
                }
                writer.Write(']');
                break;
            case JsonValueKind.String:
                AppendString(writer, item.GetString()!);
                break;
            default:
                writer.Write(item.GetRawText());
                break;
        }
    }

    private static void AppendString(TextWriter writer, string value)
    {
        writer.Write('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '"': writer.Write("\\\""); break;
                case '\\': writer.Write("\\\\"); break;
                case '\b': writer.Write("\\b"); break;
                case '\f': writer.Write("\\f"); break;
                case '\n': writer.Write("\\n"); break;
                case '\r': writer.Write("\\r"); break;
                case '\t': writer.Write("\\t"); break;
                case < ' ': writer.Write("\\u" + ((int)character).ToString("x4", Invariant)); break;
                default: writer.Write(character); break;
            }
        }
        writer.Write('"');
    }
}
