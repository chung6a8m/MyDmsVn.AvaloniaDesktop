using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;

internal sealed partial class ReceiptWorkspaceView : UserControl
{
    public ReceiptWorkspaceView() => InitializeComponent();

    private async void ShowPreview(object? sender, RoutedEventArgs args)
    {
        if (DataContext is ReceiptWorkspaceViewModel model && TopLevel.GetTopLevel(this) is Window owner)
            await model.ShowPreviewAsync(owner);
    }
}
