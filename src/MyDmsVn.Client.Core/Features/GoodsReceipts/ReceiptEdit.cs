using System.Globalization;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.GoodsReceipts;

public sealed record ReceiptEdit(DateOnly? ReceiptDate, int? WarehouseId, int? EmployeeId, string? Note,
    string CultureName, IReadOnlyList<ReceiptRawLine> Lines, long? ReceiptId = null, string? OriginalVersion = null,
    string? ReceiptNumber = null, PendingOperation? PendingIdentity = null, ReceiptSubmission? PendingSubmission = null,
    bool IsPosted = false, string? WarehouseDisplay = null, string? EmployeeDisplay = null, string? PostedAtUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NeedsServerReview = false)
{
    [JsonIgnore]
    public Guid? PendingOperationId => PendingIdentity?.OperationId;

    [JsonIgnore]
    public decimal? PreviewTotal
    {
        get
        {
            var culture = CultureInfo.GetCultureInfo(CultureName);
            var values = new List<(decimal Quantity, decimal UnitValue)>(Lines.Count);
            foreach (var line in Lines)
            {
                if (!TryParseQuantity(line.Quantity, culture, out var quantity) ||
                    !TryParseUnitCost(line.UnitCost, culture, out var cost))
                    return null;
                values.Add((quantity, cost));
            }
            return DocumentEditRules.PreviewAmount(values);
        }
    }

    public IReadOnlyList<ReceiptFieldError> Validate(out ReceiptSubmission? submission)
    {
        var culture = CultureInfo.GetCultureInfo(CultureName);
        var errors = new List<ReceiptFieldError>();
        if (IsPosted)
            errors.Add(new(null, null, "GoodsReceipt.AlreadyPosted"));
        if (ReceiptDate.GetValueOrDefault() == default)
            errors.Add(new(null, "receiptDate", "Validation.Required"));
        if (WarehouseId is not > 0)
            errors.Add(new(null, "warehouseId", "Validation.Required"));
        if (EmployeeId is not > 0)
            errors.Add(new(null, "employeeId", "Validation.Required"));
        if (!DocumentEditRules.IsValidNote(Note))
            errors.Add(new(null, "note", "Validation.InvalidNote"));
        if (ReceiptId.HasValue ? ReceiptId <= 0 || !WriteIntent.IsRowVersion(OriginalVersion) : OriginalVersion is not null)
            errors.Add(new(null, "expectedVersion", "GoodsReceipt.InvalidRowVersion"));
        if (Lines.Count is < 1 or > 200)
            errors.Add(new(null, "lines", "Validation.LineCount"));

        var lineIds = new HashSet<Guid>();
        var serverIds = new HashSet<long>();
        var products = new HashSet<int>();
        var lines = new List<ReceiptSubmittedLine>(Lines.Count);
        foreach (var line in Lines)
        {
            if (line.LineId == Guid.Empty || !lineIds.Add(line.LineId) ||
                (line.ReceiptLineId is { } id && (!ReceiptId.HasValue || id <= 0 || !serverIds.Add(id))))
                errors.Add(new(line.LineId, null, "GoodsReceipt.InvalidLineIdentity"));
            if (line.ProductId is not > 0)
                errors.Add(new(line.LineId, "productId", "Validation.Required"));
            else if (!products.Add(line.ProductId.Value))
                errors.Add(new(line.LineId, "productId", "GoodsReceipt.DuplicateProduct"));
            if (!TryParseQuantity(line.Quantity, culture, out var quantity))
                errors.Add(new(line.LineId, "quantity", "Validation.PrecisionScale"));
            if (!TryParseUnitCost(line.UnitCost, culture, out var cost))
                errors.Add(new(line.LineId, "unitCost", "Validation.PrecisionScale"));
            lines.Add(new(line.LineId, line.ProductId.GetValueOrDefault(), quantity, cost));
        }

        submission = errors.Count == 0
            ? new(ReceiptDate!.Value, WarehouseId!.Value, EmployeeId!.Value, Note, lines, ReceiptId, OriginalVersion)
            : null;
        return errors.AsReadOnly();
    }

    public static ReceiptEdit FromServer(ReceiptDetail receipt, CultureInfo culture) =>
        new(receipt.ReceiptDate, receipt.Warehouse.Id, receipt.Employee.Id, receipt.Note, culture.Name,
            Array.AsReadOnly(receipt.Lines.Select(line =>
            {
                DocumentEditRules.SplitProductDisplayName(line.ProductDisplayName, out var code, out var name);
                return new ReceiptRawLine(Guid.NewGuid(), line.ReceiptLineId, line.ProductId, code, name,
                    null, line.Quantity.ToString("0.####", culture), line.UnitCost.ToString("0.####", culture));
            }).ToArray()), receipt.ReceiptId, receipt.Version, receipt.ReceiptNumber,
            IsPosted: receipt.Status == DocumentStatus.Posted, WarehouseDisplay: receipt.Warehouse.DisplayName,
            EmployeeDisplay: receipt.Employee.DisplayName, PostedAtUtc: receipt.PostedAtUtc);

    public static ReceiptEdit? ApplyCommitted(ReceiptEdit current, ReceiptSubmission submitted, ReceiptDetail result)
    {
        if (current.ReceiptId != submitted.ReceiptId || current.OriginalVersion != submitted.OriginalVersion ||
            !submitted.MatchesDraft(result))
            return null;

        var ids = submitted.Lines.Zip(result.Lines).ToDictionary(pair => pair.First.LineId, pair => pair.Second.ReceiptLineId);
        return current with
        {
            ReceiptId = result.ReceiptId,
            OriginalVersion = result.Version,
            ReceiptNumber = result.ReceiptNumber,
            Lines = Array.AsReadOnly(current.Lines.Select(line => ids.TryGetValue(line.LineId, out var id)
                ? line with { ReceiptLineId = id } : line).ToArray()),
            PendingIdentity = null,
            PendingSubmission = null
        };
    }

    public bool MatchesServerDraft(ReceiptDetail result)
    {
        Validate(out var submitted);
        return ReceiptId == result.ReceiptId && OriginalVersion == result.Version && submitted?.MatchesDraft(result) == true;
    }

    public static bool TryParseQuantity(string text, CultureInfo culture, out decimal value) =>
        DocumentEditRules.TryParseNumber(text, culture, DocumentEditRules.QuantityMax, positive: true, out value);

    public static bool TryParseUnitCost(string text, CultureInfo culture, out decimal value) =>
        DocumentEditRules.TryParseNumber(text, culture, DocumentEditRules.UnitValueMax, positive: false, out value);
}
