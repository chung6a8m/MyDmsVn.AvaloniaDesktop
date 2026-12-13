using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal sealed record TerminalCertificate(string DecisionId, string CaseId, string DecidedAtUtc)
{
    public bool IsWellFormed =>
        Guid.TryParseExact(DecisionId, "D", out var id) && id.ToString("D") == DecisionId &&
        id.Version == 4 && "89ab".Contains(DecisionId[19]) &&
        Regex.IsMatch(CaseId, @"\A[A-Za-z0-9_-]{1,128}\z") &&
        DateTime.TryParseExact(DecidedAtUtc, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _);
}

// Normalized from a resolution read under the current authorized session and origin.
// Retain terminal audit text verbatim for subsequent confirmation and fresh readback.
internal sealed record ResolutionReply(int? HttpStatus, OperationIdentity Identity, string State, JsonElement? Outcome,
    TerminalCertificate? Terminal, int? MasterResultId = null, JsonElement? Security = null, string? RejectionCode = null);
internal enum RecoveryDisposition { KeepPending, Committed, CertifiedNotExecuted }

internal static class RecoveryProbe
{
    public static RecoveryDisposition Classify(OperationIdentity pending, ResolutionReply reply)
    {
        if (reply.HttpStatus != 200 || pending != reply.Identity || pending.ActorUserId <= 0 ||
            pending.DeploymentEpoch == Guid.Empty || pending.OperationId.Version != 4 ||
            !"89ab".Contains(pending.OperationId.ToString("D")[19]) || !Regex.IsMatch(pending.Fingerprint, @"\A[0-9a-f]{64}\z"))
            return RecoveryDisposition.KeepPending;

        var scopes = pending.Protocol switch {
            "web5-resolution-v1" => OperationScopes.Documents,
            "master-write-v1" => OperationScopes.Master,
            _ => null
        };
        if (scopes == null || !scopes.TryGetValue(pending.Kind, out var scope) ||
            !scope.Matches(pending.Method, pending.RouteScope, pending.TargetId))
            return RecoveryDisposition.KeepPending;

        if (reply.State == "NOT_EXECUTED" && reply.Terminal is { IsWellFormed: true } &&
            reply.Outcome is null && reply.MasterResultId is null && reply.Security is null)
        {
            bool master = pending.Protocol == "master-write-v1";
            bool versionedSecurity = master && scope.RequiresTarget && pending.Kind.StartsWith("Security.", StringComparison.Ordinal);
            string securityCase = $"security-conflict-{pending.OperationId:D}";
            bool certified = reply.RejectionCode switch
            {
                null => !versionedSecurity || reply.Terminal.CaseId != securityCase,
                "Catalog.ConcurrencyConflict" => master && scope.RequiresTarget
                    && pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal)
                    && reply.Terminal.CaseId == $"rv-conflict-{pending.OperationId:D}",
                "Security.RevisionConflict" => versionedSecurity && reply.Terminal.CaseId == securityCase,
                _ => false
            };
            if (certified)
                return RecoveryDisposition.CertifiedNotExecuted;
        }

        if (reply.State != "COMMITTED" || reply.Terminal != null || reply.RejectionCode != null)
            return RecoveryDisposition.KeepPending;

        bool valid = pending.Protocol == "web5-resolution-v1" ? DocumentOutcome(pending, reply) : MasterOutcome(pending, reply);
        return valid ? RecoveryDisposition.Committed : RecoveryDisposition.KeepPending;
    }

    private static bool DocumentOutcome(OperationIdentity pending, ResolutionReply reply)
    {
        if (reply.MasterResultId != null || reply.Security != null ||
            reply.Outcome is not { ValueKind: JsonValueKind.Object } outcome ||
            Encoding.UTF8.GetByteCount(outcome.GetRawText()) > 1_048_576)
            return false;
        try
        {
            long id = pending.Kind switch
            {
                "Receipt.Post" => ReadOriginal<ReceiptPostedWire>(outcome) is { Status: "Posted" } post ? post.ReceiptId : 0,
                "Sales.Post" => ReadOriginal<SalesPost>(outcome) is { Status: "Posted" } post ? post.SaleId : 0,
                "Receipt.Create" or "Receipt.Update" => ReceiptResultId(ReadOriginal<ReceiptDraft>(outcome)),
                "Sales.Create" or "Sales.Update" => SalesResultId(ReadOriginal<SalesDraft>(outcome)),
                _ => 0
            };
            return id > 0 && (pending.TargetId == null || pending.TargetId == id);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // WEB5 carries the original WEB4 command result. GET DTOs have different defaults.
    private static readonly JsonSerializerOptions OriginalShape = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 15
    };

    private static T ReadOriginal<T>(JsonElement value) where T : class =>
        value.Deserialize<Envelope<T>>(OriginalShape)?.Data ?? throw new JsonException("Missing original result.");

    private sealed record SalesPost(
        [property: JsonConverter(typeof(Int64String))] long SaleId, string Status,
        [property: JsonConverter(typeof(UtcToken))] string PostedAtUtc,
        [property: JsonConverter(typeof(RowVersion))] string Version);

    private sealed record ReceiptDraft(
        [property: JsonConverter(typeof(Int64String))] long ReceiptId, string ReceiptNumber, DateOnly ReceiptDate,
        int WarehouseId, string? WarehouseDisplayName, bool WarehouseIsActive,
        int EmployeeId, string? EmployeeDisplayName, bool EmployeeIsActive, string Status, string? Note,
        string? PostedAtUtc, [property: JsonConverter(typeof(RowVersion))] string Version, ReceiptLine[] Lines);

    private sealed record ReceiptLine(
        [property: JsonConverter(typeof(Int64String))] long ReceiptLineId, int LineNumber, int ProductId,
        [property: JsonConverter(typeof(QuantityString))] decimal Quantity,
        [property: JsonConverter(typeof(PriceString))] decimal UnitCost, string? ProductDisplayName, bool ProductIsActive);

    private sealed record SalesDraft(
        [property: JsonConverter(typeof(Int64String))] long SaleId, string SaleNumber, DateOnly SaleDate,
        int CustomerId, int WarehouseId, int EmployeeId, string Status,
        [property: JsonConverter(typeof(RowVersion))] string Version, SalesLine[] Lines,
        [property: JsonConverter(typeof(AmountString))] decimal TotalAmount,
        bool CustomerIsActive, bool WarehouseIsActive, bool EmployeeIsActive,
        string CustomerDisplayName, string WarehouseDisplayName, string EmployeeDisplayName, JsonElement Note = default);

    private sealed record SalesLine(
        [property: JsonConverter(typeof(Int64String))] long SaleLineId, int LineNo, int ProductId,
        [property: JsonConverter(typeof(QuantityString))] decimal Qty,
        [property: JsonConverter(typeof(PriceString))] decimal UnitPrice, bool IsGift,
        [property: JsonConverter(typeof(AmountString))] decimal LineAmount,
        bool ProductIsActive, string Unit, string ProductDisplayName);

    private sealed class AmountString() : DecimalString(999999999999999999999999.9999m, true);

    private static bool ValidText(string value, int max) => value.Length <= max && !value.Contains('\0');

    private static bool ValidNumber(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal) && value.Length == 12 &&
        value.AsSpan(2).IndexOfAnyExceptInRange('0', '9') == -1 && value.AsSpan(2).IndexOfAnyExcept('0') >= 0;

    private static long ReceiptResultId(ReceiptDraft receipt)
    {
        if (receipt.Status != "Draft" || receipt.ReceiptDate == default || !ValidNumber(receipt.ReceiptNumber, "GR") ||
            receipt.WarehouseId <= 0 || !receipt.WarehouseIsActive || receipt.WarehouseDisplayName != null ||
            receipt.EmployeeId <= 0 || !receipt.EmployeeIsActive || receipt.EmployeeDisplayName != null ||
            receipt.PostedAtUtc != null || (receipt.Note != null && !ValidText(receipt.Note, 1000)) ||
            receipt.Lines.Length is < 1 or > 200)
            return 0;

        var ids = new HashSet<long>();
        var products = new HashSet<int>();
        for (var i = 0; i < receipt.Lines.Length; i++)
        {
            var line = receipt.Lines[i];
            if (line == null || line.ReceiptLineId <= 0 || !ids.Add(line.ReceiptLineId) ||
                line.LineNumber != i + 1 || line.ProductId <= 0 || !products.Add(line.ProductId) ||
                !line.ProductIsActive || line.ProductDisplayName != null)
                return 0;
        }
        return receipt.ReceiptId;
    }

    private static long SalesResultId(SalesDraft sale)
    {
        if (sale.Status != "Draft" || sale.SaleDate == default || !ValidNumber(sale.SaleNumber, "SA") ||
            sale.CustomerId <= 0 || sale.WarehouseId <= 0 || sale.EmployeeId <= 0 ||
            !sale.CustomerIsActive || !sale.WarehouseIsActive || !sale.EmployeeIsActive ||
            !ValidText(sale.CustomerDisplayName, 291) || !ValidText(sale.WarehouseDisplayName, 291) ||
            !ValidText(sale.EmployeeDisplayName, 291) || sale.Lines.Length is < 1 or > 200)
            return 0;
        if (sale.Note.ValueKind != JsonValueKind.Undefined &&
            (sale.Note.ValueKind != JsonValueKind.String || !ValidText(sale.Note.GetString()!, 1000)))
            return 0;

        var ids = new HashSet<long>();
        BigInteger total = 0;
        for (var i = 0; i < sale.Lines.Length; i++)
        {
            var line = sale.Lines[i];
            if (line == null || line.SaleLineId <= 0 || !ids.Add(line.SaleLineId) || line.LineNo != i + 1 ||
                line.ProductId <= 0 || !line.ProductIsActive || !ValidText(line.Unit, 32) ||
                string.IsNullOrWhiteSpace(line.Unit) || !ValidText(line.ProductDisplayName, 291))
                return 0;
            // The scale-eight intermediate product can exceed System.Decimal precision.
            BigInteger product = Scaled(line.Qty) * Scaled(line.UnitPrice);
            BigInteger expected = line.IsGift ? 0 : (product + 5_000) / 10_000;
            if (Scaled(line.LineAmount) != expected) return 0;
            total += expected;
        }
        return total == Scaled(sale.TotalAmount) ? sale.SaleId : 0;
    }

    private static BigInteger Scaled(decimal value) => new(value * 10_000m);

    private static bool MasterOutcome(OperationIdentity pending, ResolutionReply reply)
    {
        if (reply.Outcome != null || reply.MasterResultId is null or <= 0 ||
            (pending.TargetId is not null && pending.TargetId != reply.MasterResultId))
            return false;
        if (pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal))
            return reply.Security is null;
        if (reply.Security is not { ValueKind: JsonValueKind.Object } security ||
            !security.TryGetProperty("revision", out var revision) || !Nonnegative(revision) ||
            !security.TryGetProperty("changed", out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        if (security.TryGetProperty("relatedRevision", out var related) && related.ValueKind != JsonValueKind.Null && !Nonnegative(related))
            return false;
        var hasCount = security.TryGetProperty("addedCount", out var count) && count.ValueKind != JsonValueKind.Null;
        return pending.Kind.EndsWith(".Import", StringComparison.Ordinal)
            ? hasCount && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int n) && n >= 0
            : !hasCount;
    }

    private static bool Nonnegative(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) && n >= 0;
}
