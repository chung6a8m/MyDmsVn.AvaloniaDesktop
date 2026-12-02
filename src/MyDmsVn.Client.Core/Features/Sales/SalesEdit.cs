using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed record SalesEdit(DateOnly? SaleDate, int? CustomerId, int? WarehouseId, int? EmployeeId,
    string? Note, string CultureName, IReadOnlyList<SalesRawLine> Lines, long? SaleId = null,
    string? OriginalVersion = null, string? SaleNumber = null, PendingOperation? PendingIdentity = null,
    SalesSubmission? PendingSubmission = null, bool IsPosted = false,
    string? CustomerDisplay = null, string? WarehouseDisplay = null, string? EmployeeDisplay = null)
{
    private const decimal QuantityMax = 99999999999999.9999m;
    private const decimal PriceMax = 999999999999999.9999m;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    [JsonIgnore]
    public Guid? PendingOperationId => PendingIdentity?.OperationId;

    [JsonIgnore]
    public decimal? PreviewTotal
    {
        get
        {
            var culture = CultureInfo.GetCultureInfo(CultureName);
            var lines = new List<SalesSubmittedLine>(Lines.Count);
            foreach (var line in Lines)
            {
                if (!TryParseQuantity(line.Quantity, culture, out decimal qty) ||
                    !TryParseUnitPrice(line.UnitPrice, culture, out decimal price))
                    return null;
                lines.Add(new(line.LineId, line.SaleLineId, line.ProductId.GetValueOrDefault(), qty, price, line.IsGift));
            }
            return Build(lines).PreviewTotal;
        }
    }

    public IReadOnlyList<SalesFieldError> Validate(out SalesSubmission? submission)
    {
        var culture = CultureInfo.GetCultureInfo(CultureName);
        List<SalesFieldError> errors = [];
        if (IsPosted)
            errors.Add(new(null, null, "SalesReceipt.DraftRequired"));
        if (!SaleDate.HasValue || SaleDate.Value == default)
            errors.Add(new(null, "saleDate", "Validation.Required"));
        if (CustomerId is not > 0)
            errors.Add(new(null, "customerId", "Validation.Required"));
        if (WarehouseId is not > 0)
            errors.Add(new(null, "warehouseId", "Validation.Required"));
        if (EmployeeId is not > 0)
            errors.Add(new(null, "employeeId", "Validation.Required"));
        if (!IsValidNote(Note))
            errors.Add(new(null, "note", "Validation.InvalidNote"));
        if (SaleId.HasValue ? SaleId <= 0 || !WriteIntent.IsRowVersion(OriginalVersion) : OriginalVersion is not null)
            errors.Add(new(null, "expectedVersion", "Sales.InvalidRowVersion"));
        if (Lines.Count is < 1 or > 200)
            errors.Add(new(null, "lines", "Validation.LineCount"));

        var lineIds = new HashSet<Guid>();
        var serverIds = new HashSet<long>();
        var lines = new List<SalesSubmittedLine>(Lines.Count);
        foreach (var line in Lines)
        {
            if (line.LineId == Guid.Empty || !lineIds.Add(line.LineId) ||
                (line.SaleLineId is { } id && (!SaleId.HasValue || id <= 0 || !serverIds.Add(id))))
                errors.Add(new(line.LineId, "saleLineId", "Sales.InvalidLineIdentity"));
            if (line.ProductId is not > 0)
                errors.Add(new(line.LineId, "productId", "Validation.Required"));
            if (!TryParseQuantity(line.Quantity, culture, out decimal qty))
                errors.Add(new(line.LineId, "qty", "Validation.PrecisionScale"));
            if (!TryParseUnitPrice(line.UnitPrice, culture, out decimal price))
                errors.Add(new(line.LineId, "unitPrice", "Validation.PrecisionScale"));
            lines.Add(new(line.LineId, line.SaleLineId, line.ProductId.GetValueOrDefault(), qty, price, line.IsGift));
        }

        submission = errors.Count == 0 ? Build(lines) : null;
        if (submission is { PreviewTotal: null })
        {
            submission = null;
            errors.Add(new(null, "lines", "SalesReceipt.AggregateOutOfRange"));
        }
        return errors.AsReadOnly();
    }

    public static SalesEdit FromServer(SaleDetail sale, CultureInfo culture) =>
        new(sale.SaleDate, sale.Customer.Id, sale.Warehouse.Id, sale.Employee.Id, sale.Note, culture.Name,
            Array.AsReadOnly(sale.Lines.Select(line =>
            {
                SplitProductDisplayName(line.ProductDisplayName, out string? code, out string? name);
                return new SalesRawLine(Guid.NewGuid(), line.SaleLineId, line.ProductId, code, name,
                    line.Unit, line.Quantity.ToString("0.####", culture), line.UnitPrice.ToString("0.####", culture), line.IsGift);
            }).ToArray()), sale.SaleId, sale.Version, sale.SaleNumber, IsPosted: sale.Status == DocumentStatus.Posted,
            CustomerDisplay: sale.Customer.DisplayName, WarehouseDisplay: sale.Warehouse.DisplayName,
            EmployeeDisplay: sale.Employee.DisplayName);

    public static SalesEdit? ApplyCommitted(SalesEdit current, SalesSubmission submitted, SaleDetail result)
    {
        if (result.Status != DocumentStatus.Draft || result.SaleId <= 0 || !WriteIntent.IsRowVersion(result.Version)
            || current.SaleId != submitted.SaleId || current.OriginalVersion != submitted.OriginalVersion
            || (submitted.SaleId is { } id && result.SaleId != id) || result.SaleDate != submitted.SaleDate
            || result.Customer.Id != submitted.CustomerId || result.Warehouse.Id != submitted.WarehouseId
            || result.Employee.Id != submitted.EmployeeId || result.Lines.Count != submitted.Lines.Count)
            return null;

        var ids = new Dictionary<Guid, long>();
        var resultIds = new HashSet<long>();
        for (int i = 0; i < submitted.Lines.Count; i++)
        {
            var sent = submitted.Lines[i];
            var actual = result.Lines[i];
            if (actual.LineNo != i + 1 || actual.SaleLineId <= 0 || !resultIds.Add(actual.SaleLineId) ||
                (sent.SaleLineId.HasValue && sent.SaleLineId != actual.SaleLineId) ||
                sent.ProductId != actual.ProductId || sent.Quantity != actual.Quantity ||
                sent.UnitPrice != actual.UnitPrice || sent.IsGift != actual.IsGift || !ids.TryAdd(sent.LineId, actual.SaleLineId))
                return null;
        }

        // Stable IDs let the editor adopt server-assigned IDs even after moving or
        // removing submitted lines. Everything the user is currently typing stays raw.
        return current with
        {
            SaleId = result.SaleId,
            OriginalVersion = result.Version,
            SaleNumber = result.SaleNumber,
            Lines = Array.AsReadOnly(current.Lines.Select(line => ids.TryGetValue(line.LineId, out long lineId)
                ? line with { SaleLineId = lineId } : line).ToArray()),
            PendingIdentity = null,
            PendingSubmission = null,
        };
    }

    public static bool TryParseQuantity(string text, CultureInfo culture, out decimal value) =>
        TryParseNumber(text, culture, QuantityMax, positive: true, out value);

    public static bool TryParseUnitPrice(string text, CultureInfo culture, out decimal value) =>
        TryParseNumber(text, culture, PriceMax, positive: false, out value);

    private static bool TryParseNumber(string text, CultureInfo culture, decimal max, bool positive, out decimal value)
    {
        value = default;
        if (string.IsNullOrEmpty(text) || text.Length > 64)
            return false;
        string separator = culture.NumberFormat.NumberDecimalSeparator;
        int split = text.IndexOf(separator, StringComparison.Ordinal);
        var whole = split < 0 ? text.AsSpan() : text.AsSpan(0, split);
        var fraction = split < 0 ? default : text.AsSpan(split + separator.Length);
        if (whole.IsEmpty || whole.IndexOfAnyExceptInRange('0', '9') >= 0 ||
            (split >= 0 && (fraction.Length is < 1 or > 4 || fraction.IndexOfAnyExceptInRange('0', '9') >= 0)))
            return false;
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, culture, out value)
            && value <= max && (!positive || value > 0);
    }

    private SalesSubmission Build(IReadOnlyList<SalesSubmittedLine> lines) =>
        new(SaleDate.GetValueOrDefault(), CustomerId.GetValueOrDefault(), WarehouseId.GetValueOrDefault(),
            EmployeeId.GetValueOrDefault(), Note, lines, SaleId, OriginalVersion);

    private static bool IsValidNote(string? value)
    {
        if (value is null)
            return true;
        if (value.Length > 1000 || value.Contains('\0'))
            return false;
        try
        {
            _ = Utf8.GetByteCount(value);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static void SplitProductDisplayName(string? display, out string? code, out string? name)
    {
        int split = display?.IndexOf(" - ", StringComparison.Ordinal) ?? -1;
        code = split > 0 ? display![..split] : null;
        name = split > 0 ? display![(split + 3)..] : display;
    }
}
