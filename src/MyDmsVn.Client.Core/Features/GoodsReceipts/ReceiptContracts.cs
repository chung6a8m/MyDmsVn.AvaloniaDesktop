using System.Globalization;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.GoodsReceipts;

public sealed record ReceiptRawLine(Guid LineId, long? ReceiptLineId, int? ProductId, string? ProductCode,
    string? ProductName, string? Unit, string Quantity, string UnitCost);

public sealed record ReceiptSubmittedLine(Guid LineId, int ProductId, decimal Quantity, decimal UnitCost);

public sealed record ReceiptFieldError(Guid? LineId, string? Field, string Code);

public sealed class ReceiptSubmission
{
    private static readonly string[] HeaderFields = ["receiptDate", "warehouseId", "employeeId", "note", "lines", "expectedVersion"];
    private static readonly string[] LineFields = ["productId", "quantity", "unitCost"];

    public ReceiptSubmission(DateOnly receiptDate, int warehouseId, int employeeId, string? note,
        IReadOnlyList<ReceiptSubmittedLine> lines, long? receiptId = null, string? originalVersion = null)
    {
        ReceiptDate = receiptDate;
        WarehouseId = warehouseId;
        EmployeeId = employeeId;
        Note = note;
        Lines = Array.AsReadOnly(lines.ToArray());
        ReceiptId = receiptId;
        OriginalVersion = originalVersion;
    }

    public DateOnly ReceiptDate { get; }
    public int WarehouseId { get; }
    public int EmployeeId { get; }
    public string? Note { get; }
    public IReadOnlyList<ReceiptSubmittedLine> Lines { get; }
    public long? ReceiptId { get; }
    public string? OriginalVersion { get; }

    [JsonIgnore]
    public decimal? PreviewTotal =>
        DocumentEditRules.PreviewAmount(Lines.Select(line => (line.Quantity, line.UnitCost)));

    internal bool MatchesDraft(ReceiptDetail result)
    {
        if (result.Status != DocumentStatus.Draft || result.PostedAtUtc is not null ||
            result.ReceiptId <= 0 || !WriteIntent.IsRowVersion(result.Version) ||
            (ReceiptId.HasValue && ReceiptId != result.ReceiptId) ||
            result.ReceiptDate != ReceiptDate || result.Warehouse.Id != WarehouseId ||
            result.Employee.Id != EmployeeId || result.Note != Note || result.Lines.Count != Lines.Count)
            return false;

        var clientLineIds = new HashSet<Guid>();
        var serverLineIds = new HashSet<long>();
        var productIds = new HashSet<int>();
        for (int i = 0; i < Lines.Count; i++)
        {
            var sent = Lines[i];
            var actual = result.Lines[i];
            if (actual.LineNumber != i + 1 || actual.ReceiptLineId <= 0 || !serverLineIds.Add(actual.ReceiptLineId) ||
                sent.LineId == Guid.Empty || !clientLineIds.Add(sent.LineId) || !productIds.Add(sent.ProductId) ||
                sent.ProductId != actual.ProductId || sent.Quantity != actual.Quantity || sent.UnitCost != actual.UnitCost)
                return false;
        }
        return true;
    }

    public IReadOnlyList<ReceiptFieldError> MapErrors(ClientApiError? error)
    {
        if (error is null)
            return [];
        var fields = error.Details.Where(detail => DocumentEditRules.IsErrorCode(detail.Code)).Select(Map).Distinct().ToArray();
        return fields.Length > 0 ? Array.AsReadOnly(fields)
            : [new(null, null, DocumentEditRules.IsErrorCode(error.Code) ? error.Code : "GoodsReceipt.SubmissionRejected")];

        ReceiptFieldError Map(ClientApiErrorDetail detail)
        {
            var field = DocumentEditRules.WithoutRequestPrefix(detail.Field);
            if (DocumentEditRules.TryGetLineField(field, Lines.Count, LineFields, out var index, out var lineField))
                return new(Lines[index].LineId, lineField, detail.Code);
            return new(null, HeaderFields.FirstOrDefault(name => name.Equals(field, StringComparison.OrdinalIgnoreCase)),
                detail.Code);
        }
    }
}

public sealed record ReceiptWriteContext(OperationCapabilityContext? Operation, bool CanRead, bool CanWrite, bool CanPost);
public sealed record ReceiptWriteBaseline(bool Authorized, ReceiptDetail? Current);
public sealed record ReceiptWriteResult(RecoveryCheck Recovery, IReadOnlyList<ReceiptFieldError> Errors);

public interface IReceiptWriteApi
{
    Task<ReceiptWriteContext> ReadReceiptWriteContextAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<ReceiptWriteBaseline> ReadReceiptWriteBaselineAsync(SessionSnapshot session, long? receiptId, bool posting,
        CancellationToken cancellationToken);
    string FingerprintReceiptWrite(ReceiptSubmission submission);
    WriteIntent PrepareReceiptWrite(SessionSnapshot session, Guid deploymentEpoch, ReceiptSubmission submission);
    string FingerprintReceiptPost(long receiptId, string originalVersion);
    WriteIntent PrepareReceiptPost(SessionSnapshot session, Guid deploymentEpoch, long receiptId, string originalVersion);
}
