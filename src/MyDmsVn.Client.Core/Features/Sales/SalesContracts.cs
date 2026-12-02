using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed record SalesRawLine(Guid LineId, long? SaleLineId, int? ProductId, string? ProductCode,
    string? ProductName, string? Unit, string Quantity, string UnitPrice, bool IsGift);

public sealed record SalesSubmittedLine(Guid LineId, long? SaleLineId, int ProductId,
    decimal Quantity, decimal UnitPrice, bool IsGift);

public sealed record SalesFieldError(Guid? LineId, string? Field, string Code)
{
    internal static bool IsCode(string code) => code.Length is > 0 and <= 128 &&
        code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
}

public sealed class SalesSubmission
{
    private const decimal AmountLimit = 999999999999999999999999.9999m;
    private static readonly string[] HeaderFields = ["saleDate", "customerId", "warehouseId", "employeeId", "note", "lines", "expectedVersion"];
    private static readonly string[] LineFields = ["saleLineId", "productId", "qty", "unitPrice", "isGift"];

    public SalesSubmission(DateOnly saleDate, int customerId, int warehouseId, int employeeId, string? note,
        IReadOnlyList<SalesSubmittedLine> lines, long? saleId = null, string? originalVersion = null)
    {
        SaleDate = saleDate;
        CustomerId = customerId;
        WarehouseId = warehouseId;
        EmployeeId = employeeId;
        Note = note;
        Lines = Array.AsReadOnly(lines.ToArray());
        SaleId = saleId;
        OriginalVersion = originalVersion;
    }

    public DateOnly SaleDate { get; }
    public int CustomerId { get; }
    public int WarehouseId { get; }
    public int EmployeeId { get; }
    public string? Note { get; }
    public IReadOnlyList<SalesSubmittedLine> Lines { get; }
    public long? SaleId { get; }
    public string? OriginalVersion { get; }

    [JsonIgnore]
    public decimal? PreviewTotal
    {
        get
        {
            BigInteger total = 0;
            foreach (var line in Lines)
            {
                if (line.IsGift)
                    continue;
                BigInteger quantity = new(line.Quantity * 10_000m);
                BigInteger price = new(line.UnitPrice * 10_000m);
                total += (quantity * price + 5_000) / 10_000;
            }

            return total >= 0 && total <= new BigInteger(AmountLimit * 10_000m)
                ? (decimal)total / 10_000m : null;
        }
    }

    internal bool MatchesResult(SaleDetail result)
    {
        if (result.Status != DocumentStatus.Draft || result.SaleId <= 0 || !WriteIntent.IsRowVersion(result.Version)
            || (SaleId is { } id && result.SaleId != id) || result.SaleDate != SaleDate
            || result.Customer.Id != CustomerId || result.Warehouse.Id != WarehouseId
            || result.Employee.Id != EmployeeId || result.Note != Note || result.Lines.Count != Lines.Count)
            return false;

        var clientLineIds = new HashSet<Guid>();
        var resultLineIds = new HashSet<long>();
        for (int i = 0; i < Lines.Count; i++)
        {
            var sent = Lines[i];
            var actual = result.Lines[i];
            if (actual.LineNo != i + 1 || actual.SaleLineId <= 0 || !resultLineIds.Add(actual.SaleLineId)
                || sent.LineId == Guid.Empty || !clientLineIds.Add(sent.LineId)
                || (sent.SaleLineId.HasValue && sent.SaleLineId != actual.SaleLineId)
                || sent.ProductId != actual.ProductId || sent.Quantity != actual.Quantity
                || sent.UnitPrice != actual.UnitPrice || sent.IsGift != actual.IsGift)
                return false;
        }
        return true;
    }

    public IReadOnlyList<SalesFieldError> MapErrors(ClientApiError? error)
    {
        if (error is null)
            return [];
        var details = error.Details.Where(detail => SalesFieldError.IsCode(detail.Code)).Select(Map).Distinct().ToArray();
        return details.Length != 0 ? Array.AsReadOnly(details)
            : [new(null, null, SalesFieldError.IsCode(error.Code) ? error.Code : "Sales.SubmissionRejected")];

        SalesFieldError Map(ClientApiErrorDetail detail)
        {
            string? field = detail.Field;
            if (field?.StartsWith("request.", StringComparison.OrdinalIgnoreCase) == true)
                field = field["request.".Length..];
            if (field?.StartsWith("lines[", StringComparison.OrdinalIgnoreCase) == true)
            {
                int end = field.IndexOf(']');
                if (end > "lines[".Length && end + 2 < field.Length && field[end + 1] == '.'
                    && int.TryParse(field.AsSpan("lines[".Length, end - "lines[".Length), NumberStyles.None,
                        CultureInfo.InvariantCulture, out int index) && index < Lines.Count)
                {
                    var lineField = LineFields.FirstOrDefault(candidate => candidate.Equals(field[(end + 2)..], StringComparison.OrdinalIgnoreCase));
                    if (lineField is not null)
                        return new(Lines[index].LineId, lineField, detail.Code);
                }
            }
            return new(null, HeaderFields.FirstOrDefault(candidate => candidate.Equals(field, StringComparison.OrdinalIgnoreCase)), detail.Code);
        }
    }
}

public sealed record SalesWriteContext(OperationCapabilityContext? Operation, bool CanRead, bool CanWrite, bool CanPost = false);
public sealed record SalesWriteBaseline(bool Authorized, SaleDetail? Current);
public sealed record SalesWriteResult(RecoveryCheck Recovery, IReadOnlyList<SalesFieldError> Errors);

public interface ISalesWriteApi
{
    Task<SalesWriteContext> ReadSalesWriteContextAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<SalesWriteBaseline> ReadSalesWriteBaselineAsync(SessionSnapshot session, long? saleId, CancellationToken cancellationToken);
    string FingerprintSalesWrite(SalesSubmission submission);
    WriteIntent PrepareSalesWrite(SessionSnapshot session, Guid deploymentEpoch, SalesSubmission submission);
}
public interface ISalesPostApi
{
    Task<SalesWriteContext> ReadSalesPostContextAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<SalesWriteBaseline> ReadSalesPostBaselineAsync(SessionSnapshot session, long saleId, CancellationToken cancellationToken);
    string FingerprintSalesPost(long saleId, string originalVersion);
    WriteIntent PrepareSalesPost(SessionSnapshot session, Guid deploymentEpoch, long saleId, string originalVersion);
}
