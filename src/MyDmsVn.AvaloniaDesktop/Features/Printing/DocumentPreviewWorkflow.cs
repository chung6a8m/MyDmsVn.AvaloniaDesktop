using Avalonia.Controls;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Platform.Printing;

namespace MyDmsVn.AvaloniaDesktop.Features.Printing;

internal sealed class DocumentPreviewWorkflow(PrintPreviewService service, IPreviewPdfRenderer renderer, PdfPreviewLauncher viewer)
{
    public bool CanBegin(PrintDocument document, long? generation) => service.CanBegin(document, generation);

    public Task ShowAsync(Window owner, PrintDocument document, long id, long? generation) =>
        service.Begin(document, id, generation) is { } request
            ? new DocumentPreviewDialog(request, renderer, viewer).ShowDialog(owner)
            : Task.CompletedTask;
}
