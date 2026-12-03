using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed partial class SalesWorkspaceView : UserControl
{
    public SalesWorkspaceView() => InitializeComponent();

    private async void ShowPreview(object? sender, RoutedEventArgs args)
    {
        if (DataContext is SalesWorkspaceViewModel model && TopLevel.GetTopLevel(this) is Window owner)
            await model.ShowPreviewAsync(owner);
    }
}
