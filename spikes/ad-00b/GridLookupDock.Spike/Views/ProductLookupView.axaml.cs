using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using GridLookupDock.Spike.Lookup;

namespace GridLookupDock.Spike.Views;

public partial class ProductLookupView : UserControl
{
    private readonly TextBox _filter;
    private readonly ListBox _results;

    public ProductLookupView()
    {
        AvaloniaXamlLoader.Load(this);
        _filter = this.FindControl<TextBox>("ProductFilter")!;
        _results = this.FindControl<ListBox>("ProductResults")!;
        this.FindControl<Button>("AddProduct")!.Click += (_, _) => ChooseSelected();
        _filter.TextChanging += (_, _) => Search();
        _filter.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || _results.ItemCount == 0)
                return;

            _results.SelectedIndex = 0;
            _results.ScrollIntoView(0);
            (_results.ContainerFromIndex(0) ?? (Control)_results).Focus();
            e.Handled = true;
        };
        _results.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ChooseSelected();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        AttachedToVisualTree += (_, _) => RestoreFilter();
        DataContextChanged += (_, _) => RestoreFilter();
    }

    public event Action<ProductOption>? ProductChosen;

    private void RestoreFilter()
    {
        if (TopLevel.GetTopLevel(this) is null || DataContext is not LookupController lookup)
            return;

        _filter.Text = lookup.Query ?? "";
        Search();
    }

    private void Search()
    {
        if (TopLevel.GetTopLevel(this) is null || DataContext is not LookupController lookup)
            return;

        string text = _filter.Text ?? "";
        if (!string.Equals(text, lookup.Query, StringComparison.Ordinal))
            _ = lookup.QueryAsync(text);
    }

    private void ChooseSelected()
    {
        if (DataContext is LookupController lookup && !lookup.IsLoading &&
            _results.SelectedItem is ProductOption selected &&
            lookup.Items.FirstOrDefault(item => item.ProductId == selected.ProductId) is { } current)
        {
            ProductChosen?.Invoke(current);
        }
    }
}
