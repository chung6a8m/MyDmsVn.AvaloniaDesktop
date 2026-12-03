using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.AvaloniaDesktop.Features.Printing;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreviewButtonsFollowServerSelectionAndGrantAndReadTheSelectedDetail(bool receipt)
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-preview-"));
        const long expectedId = 29;
        long? fetched = null;
        ClientApiException Deny(long id)
        {
            fetched = id;
            return new(ApiFailure.Forbidden);
        }

        var session = new CatalogSession();
        var reads = new CatalogReads
        {
            ReadSale = id => throw Deny(id),
            ReadReceipt = id => throw Deny(id)
        };
        var preview = new DocumentPreviewWorkflow(new PrintPreviewService(session, reads), null!, null!);
        var local = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        using var sales = new SalesWorkspaceViewModel(session, reads, new SalesDrafts(local), local, null!, null!, preview);
        using var receipts = new ReceiptWorkspaceViewModel(session, reads, new ReceiptDrafts(local), local, null!, preview);

        Control view = receipt
            ? new ReceiptWorkspaceView { DataContext = receipts }
            : new SalesWorkspaceView { DataContext = sales };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        try
        {
            var scope = ReceiptScope(session.Current!);
            var generation = session.Current!.Generation;
            void RefreshScope()
            {
                sales.SetScope(scope, generation);
                receipts.SetScope(scope, generation);
            }

            RefreshScope();
            var button = view.FindControl<Button>("PreviewPdfButton")!;
            Assert.False(button.IsEnabled);
            sales.SelectedSale = Summary(expectedId);
            receipts.SelectedReceipt = new(ReceiptFixture(expectedId));
            Assert.False(button.IsEnabled);

            session.SetDocumentRead(receipt ? "goods-receipts" : "sales", true);
            RefreshScope();
            Assert.True(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = Assert.Single(window.OwnedWindows.OfType<DocumentPreviewDialog>());
            Assert.Null(fetched);
            var open = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "OpenForPrintButton");
            open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(expectedId, fetched);
            var message = Assert.Single(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "PreviewMessage");
            Assert.Equal("Máy chủ từ chối quyền đọc phiếu.", message.Text);
            dialog.Close();

            session.SetDocumentRead(receipt ? "goods-receipts" : "sales", false);
            RefreshScope();
            Assert.False(button.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }
}
