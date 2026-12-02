using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Sales;

internal static class SalesWriteCodec
{
    private const string Collection = "/api/v1/sales-receipts";
    private const string UpdateDraft = Collection + "/{saleId}/draft";
    private const string Post = Collection + "/{saleId}/post";
    private const string PostKind = "Sales.Post";
    private const decimal QuantityMax = 99999999999999.9999m;
    private const decimal PriceMax = 999999999999999.9999m;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly JsonSerializerOptions WireJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private static readonly JsonSerializerOptions FingerprintJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, SalesSubmission submission)
    {
        var (kind, method, route) = Scope(submission.SaleId);
        return Prepare(session, deploymentEpoch, kind, method, route, submission.SaleId, submission.OriginalVersion,
            Encode(submission));
    }

    internal static WriteIntent PreparePost(SessionSnapshot session, Guid deploymentEpoch, long saleId, string originalVersion) =>
        Prepare(session, deploymentEpoch, PostKind, "POST", Post, saleId, originalVersion, EncodePost(saleId, originalVersion));

    internal static string FingerprintPost(long saleId, string originalVersion) =>
        EncodePost(saleId, originalVersion, includeRequest: false).Fingerprint;

    internal static (byte[] Request, string Fingerprint) EncodePost(long saleId, string originalVersion,
        bool includeRequest = true)
    {
        if (saleId <= 0)
            throw new ArgumentOutOfRangeException(nameof(saleId));
        try
        {
            _ = ReadFields.ValidateVersion(originalVersion ?? "", "expectedVersion");
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Invalid original Sales rowversion.", nameof(originalVersion), error);
        }

        var body = new { expectedVersion = originalVersion };
        return (includeRequest ? JsonSerializer.SerializeToUtf8Bytes(body, WireJson) : [],
            Fingerprint(body, PostKind, "POST", Post, saleId));
    }

    private static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, string kind, string method,
        string route, long? saleId, string? originalVersion, (byte[] Request, string Fingerprint) encoded)
    {
        var (body, fingerprint) = encoded;
        try
        {
            return new WriteIntent(PendingOperation.CanonicalOrigin(session.Profile.Origin), "web5-resolution-v1",
                deploymentEpoch, session.Identity.UserId, fingerprint, kind, method, route, saleId,
                body, originalVersion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    internal static string Fingerprint(SalesSubmission submission) => Encode(submission, includeRequest: false).Fingerprint;

    internal static (byte[] Request, string Fingerprint) Encode(SalesSubmission submission, bool includeRequest = true)
    {
        ValidateHeader(submission);
        var lines = new WireLine[submission.Lines.Count];
        var saved = new HashSet<long>();
        for (int index = 0; index < lines.Length; index++)
        {
            var line = submission.Lines[index];
            if (line.ProductId <= 0 || line.SaleLineId is <= 0
                || (line.SaleLineId is { } id && (submission.SaleId is null || !saved.Add(id))))
                throw new ArgumentException("Invalid Sales line identity.", nameof(submission));
            if (line.Quantity <= 0 || line.Quantity > QuantityMax || decimal.Round(line.Quantity, 4) != line.Quantity
                || line.UnitPrice < 0 || line.UnitPrice > PriceMax || decimal.Round(line.UnitPrice, 4) != line.UnitPrice)
                throw new ArgumentException("Invalid Sales line decimal.", nameof(submission));

            lines[index] = new WireLine((line.SaleLineId ?? 0).ToString(Invariant), line.ProductId,
                line.Quantity.ToString("F4", Invariant), line.UnitPrice.ToString("F4", Invariant), line.IsGift);
        }

        var body = new WireDraft(submission.SaleDate.ToString("yyyy-MM-dd", Invariant), submission.CustomerId,
            submission.WarehouseId, submission.EmployeeId, submission.Note, lines, submission.OriginalVersion);

        var (kind, method, route) = Scope(submission.SaleId);
        return (includeRequest ? JsonSerializer.SerializeToUtf8Bytes(body, WireJson) : [],
            Fingerprint(body, kind, method, route, submission.SaleId));
    }

    private static string Fingerprint<T>(T body, string kind, string method, string route, long? saleId)
    {
        // WEB5 uses the WEB4 canonical document fingerprint. In that form a missing
        // note is always JSON null, while Create has no expectedVersion member.
        var canonical = JsonSerializer.SerializeToElement(new
        {
            body,
            contract = "web4-v1",
            method,
            operationKind = kind,
            requestTargetId = saleId?.ToString(Invariant),
            routeScope = route
        }, FingerprintJson);

        return Hash(canonical);
    }

    private static void ValidateHeader(SalesSubmission submission)
    {
        if (submission.SaleId is <= 0 || (submission.SaleId is null) != (submission.OriginalVersion is null)
            || submission.SaleDate == default || submission.CustomerId <= 0 || submission.WarehouseId <= 0
            || submission.EmployeeId <= 0 || submission.Lines.Count is < 1 or > 200
            || submission.Note?.Length > 1000 || submission.Note?.Contains('\0') == true)
            throw new ArgumentException("Invalid Sales draft header.", nameof(submission));
        if (submission.OriginalVersion is { } version)
        {
            try
            {
                _ = ReadFields.ValidateVersion(version, "expectedVersion");
            }
            catch (JsonException error)
            {
                throw new ArgumentException("Invalid original Sales rowversion.", nameof(submission), error);
            }
        }
        if (submission.Note is { } text)
            _ = Utf8.GetByteCount(text);
    }

    private static (string Kind, string Method, string Route) Scope(long? target) =>
        target.HasValue ? ("Sales.Update", "PUT", UpdateDraft) : ("Sales.Create", "POST", Collection);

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

    private sealed record WireLine(string SaleLineId, int ProductId, string Qty, string UnitPrice, bool IsGift);

    private sealed record WireDraft(string SaleDate, int CustomerId, int WarehouseId, int EmployeeId, string? Note,
        IReadOnlyList<WireLine> Lines,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExpectedVersion);
}
