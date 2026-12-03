using System.Globalization;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Documents.Printing;

public enum PrintDocument { Sale, Receipt }
public enum PaperSize { A4, A5 }
public sealed record PrintOptions(PaperSize PaperSize, bool Landscape);
public sealed record PrintSnapshot(string DocumentKind, string DocumentNumber, string Status, DateOnly? DocumentDate,
    string? Warehouse, string? Party, string Version, DateTimeOffset RetrievedAt, IReadOnlyList<PrintLine> Lines,
    decimal? TotalAmount = null);
public sealed record PrintLine(string Code, string Name, string? Unit, decimal Quantity, decimal? UnitPrice, bool Gift,
    decimal? Amount = null);

public interface IPreviewPdfRenderer
{
    byte[] Render(PrintSnapshot snapshot, PrintOptions options);
}

public sealed class PrintPreviewService(ISessionClient session, IDocumentDetailReader reads)
{
    public bool CanBegin(PrintDocument document, long? generation) =>
        session.Current is { } current && current.Generation == generation && CanRead(current, document);

    public PrintPreviewRequest? Begin(PrintDocument document, long id, long? generation)
    {
        if (id <= 0 || session.Current is not { } current || current.Generation != generation || !CanRead(current, document))
            return null;

        return new PrintPreviewRequest(session, reads, current, document, id);
    }

    internal static bool CanRead(SessionSnapshot current, PrintDocument document) =>
        current.Capabilities.GetValueOrDefault(document switch
        {
            PrintDocument.Sale => "sales",
            PrintDocument.Receipt => "goods-receipts",
            _ => throw new ArgumentOutOfRangeException(nameof(document))
        })?.CanRead == true;
}

public sealed class PrintPreviewRequest
{
    private readonly ISessionClient _session;
    private readonly IDocumentDetailReader _reads;
    private readonly SessionSnapshot _origin;
    private readonly PrintDocument _document;
    private readonly long _id;

    internal PrintPreviewRequest(ISessionClient session, IDocumentDetailReader reads, SessionSnapshot origin,
        PrintDocument document, long id)
    {
        _session = session;
        _reads = reads;
        _origin = origin;
        _document = document;
        _id = id;
    }

    public string SuggestedFileName => $"preview-{(_document == PrintDocument.Sale ? "sale" : "receipt")}-{_id.ToString(CultureInfo.InvariantCulture)}.pdf";

    // Atomically check the session and the current feature grant at the point of handoff.
    public bool TryRelease(Action release)
    {
        bool released = false;
        _session.TryRunIfCurrent(_origin, () =>
        {
            if (_session.Current is { } current && PrintPreviewService.CanRead(current, _document))
            {
                release();
                released = true;
            }
        });
        return released;
    }

    public async Task<PrintSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<PrintSnapshot>? read = null;
        if (!TryRelease(() => read = ReadAsync(cancellationToken)))
            throw new OperationCanceledException();

        var snapshot = await read!.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryRelease(static () => { }))
            throw new OperationCanceledException();
        return snapshot;
    }

    private async Task<PrintSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        if (_document == PrintDocument.Sale)
        {
            var sale = await _reads.GetSaleAsync(_id, cancellationToken).ConfigureAwait(false);
            if (sale.SaleId != _id)
                throw new ClientApiException(ApiFailure.InvalidResponse);
            var lines = sale.Lines.Select(line => new PrintLine(ProductId(line.ProductId),
                line.ProductDisplayName ?? "—", line.Unit, line.Quantity, line.UnitPrice, line.IsGift, line.LineAmount)).ToArray();
            return new("Phiếu bán hàng", sale.SaleNumber, Status(sale.Status), sale.SaleDate,
                ReferenceLabel(sale.Warehouse), ReferenceLabel(sale.Customer), sale.Version, DateTimeOffset.UtcNow,
                Array.AsReadOnly(lines), sale.TotalAmount);
        }

        var receipt = await _reads.GetReceiptAsync(_id, cancellationToken).ConfigureAwait(false);
        if (receipt.ReceiptId != _id)
            throw new ClientApiException(ApiFailure.InvalidResponse);
        var receiptLines = receipt.Lines.Select(line => new PrintLine(ProductId(line.ProductId),
            line.ProductDisplayName ?? "—", null, line.Quantity, line.UnitCost, false)).ToArray();
        return new("Phiếu nhập hàng", receipt.ReceiptNumber, Status(receipt.Status), receipt.ReceiptDate,
            ReferenceLabel(receipt.Warehouse), null, receipt.Version, DateTimeOffset.UtcNow, Array.AsReadOnly(receiptLines));
    }

    private static string ProductId(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string ReferenceLabel(DocumentReference reference) =>
        reference.DisplayName ?? $"ID {reference.Id.ToString(CultureInfo.InvariantCulture)}";
    private static string Status(DocumentStatus status) => status == DocumentStatus.Posted ? "Đã ghi sổ" : "Bản nháp trên máy chủ";
}
