using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Api.Operations;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.GoodsReceipts;

internal static class ReceiptWriteCodec
{
    private const string Collection = "/api/v1/goods-receipts";
    private const string UpdateDraft = Collection + "/{receiptId}/draft";
    private const string Post = Collection + "/{receiptId}/post";
    private const string PostKind = "Receipt.Post";
    private const decimal QuantityMax = 99999999999999.9999m;
    private const decimal UnitCostMax = 999999999999999.9999m;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly JsonSerializerOptions WireJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static WriteIntent Prepare(SessionSnapshot session, Guid epoch, ReceiptSubmission submission)
    {
        var (kind, method, route) = Scope(submission.ReceiptId);
        return Prepare(session, epoch, kind, method, route, submission.ReceiptId, submission.OriginalVersion,
            Encode(submission));
    }

    internal static WriteIntent PreparePost(SessionSnapshot session, Guid epoch, long receiptId, string originalVersion) =>
        Prepare(session, epoch, PostKind, "POST", Post, receiptId, originalVersion, EncodePost(receiptId, originalVersion));

    internal static (byte[] Request, string Fingerprint) EncodePost(long receiptId, string originalVersion, bool includeRequest = true)
    {
        if (receiptId <= 0)
            throw new ArgumentOutOfRangeException(nameof(receiptId));
        ValidateVersion(originalVersion);

        var body = new { expectedVersion = originalVersion };
        return (includeRequest ? JsonSerializer.SerializeToUtf8Bytes(body, WireJson) : [],
            DocumentFingerprint.Compute(body, PostKind, "POST", Post, receiptId));
    }

    internal static (byte[] Request, string Fingerprint) Encode(ReceiptSubmission submission, bool includeRequest = true)
    {
        ValidateHeader(submission);

        var products = new HashSet<int>();
        var lines = new WireLine[submission.Lines.Count];
        for (int index = 0; index < lines.Length; index++)
        {
            var line = submission.Lines[index];
            if (line.ProductId <= 0 || !products.Add(line.ProductId))
                throw new ArgumentException("Receipt products must be positive and unique.", nameof(submission));
            if (line.Quantity <= 0 || line.Quantity > QuantityMax || decimal.Round(line.Quantity, 4) != line.Quantity
                || line.UnitCost < 0 || line.UnitCost > UnitCostMax || decimal.Round(line.UnitCost, 4) != line.UnitCost)
                throw new ArgumentException("Invalid receipt quantity or unit cost.", nameof(submission));

            lines[index] = new WireLine(line.ProductId, line.Quantity.ToString("F4", Invariant),
                line.UnitCost.ToString("F4", Invariant));
        }

        var body = new WireDraft(submission.ReceiptDate.ToString("yyyy-MM-dd", Invariant),
            submission.WarehouseId, submission.EmployeeId, submission.Note, lines, submission.OriginalVersion);
        var (kind, method, route) = Scope(submission.ReceiptId);
        return (includeRequest ? JsonSerializer.SerializeToUtf8Bytes(body, WireJson) : [],
            DocumentFingerprint.Compute(body, kind, method, route, submission.ReceiptId));
    }

    private static WriteIntent Prepare(SessionSnapshot session, Guid epoch, string kind, string method, string route,
        long? receiptId, string? originalVersion, (byte[] Request, string Fingerprint) encoded)
    {
        var (body, fingerprint) = encoded;
        try
        {
            return new WriteIntent(PendingOperation.CanonicalOrigin(session.Profile.Origin), "web5-resolution-v1",
                epoch, session.Identity.UserId, fingerprint, kind, method, route, receiptId, body, originalVersion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    private static void ValidateHeader(ReceiptSubmission submission)
    {
        if (submission.ReceiptId is <= 0 || (submission.ReceiptId is null) != (submission.OriginalVersion is null)
            || submission.ReceiptDate == default || submission.WarehouseId <= 0 || submission.EmployeeId <= 0
            || submission.Lines.Count is < 1 or > 200 || submission.Note?.Length > 1000 || submission.Note?.Contains('\0') == true)
            throw new ArgumentException("Invalid receipt draft header.", nameof(submission));
        if (submission.OriginalVersion is { } version)
            ValidateVersion(version);
        if (submission.Note is { } text)
            _ = Utf8.GetByteCount(text);
    }

    private static void ValidateVersion(string originalVersion)
    {
        try
        {
            _ = ReadFields.ValidateVersion(originalVersion ?? "", "expectedVersion");
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Invalid original receipt rowversion.", nameof(originalVersion), error);
        }
    }

    private static (string Kind, string Method, string Route) Scope(long? target) =>
        target.HasValue ? ("Receipt.Update", "PUT", UpdateDraft) : ("Receipt.Create", "POST", Collection);

    private sealed record WireLine(int ProductId, string Quantity, string UnitCost);
    private sealed record WireDraft(string ReceiptDate, int WarehouseId, int EmployeeId, string? Note,
        IReadOnlyList<WireLine> Lines,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExpectedVersion);
}
