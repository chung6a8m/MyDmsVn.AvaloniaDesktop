using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

internal sealed class ProductLookupColumn : DataGridTextColumn
{
    protected override Control GenerateEditingElementDirect(DataGridCell cell, object dataItem) =>
        new ProductLookupTextBox { Name = "CellTextBox", Theme = CellTextBoxTheme };
}

internal sealed class ProductLookupTextBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);
    private readonly ListBox _results = new()
    {
        Focusable = false, MaxHeight = 200,
        ItemTemplate = new FuncDataTemplate<Product>((option, _) =>
            new TextBlock { Text = option is null ? "" : $"{option.Code}    {option.Name}    {option.Unit}" })
    };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Popup _popup;
    private ProductEditSession? _shownEdit;
    private ResultPress? _press;
    private sealed record ResultPress(IPointer Pointer, ProductEditSession Edit, long Generation, Product Option);

    internal event Action<Product>? Chosen;

    public ProductLookupTextBox()
    {
        AutomationProperties.SetAutomationId(_results, "InlineProductResults");
        AutomationProperties.SetName(_results, "Kết quả sản phẩm");
        _results.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters = { new Setter(FocusableProperty, false) }
        });
        _results.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        _results.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);
        var panel = new StackPanel { Width = 350, Children = { _results, _status } };
        _popup = new Popup
        {
            PlacementTarget = this, Placement = PlacementMode.BottomEdgeAlignedLeft,
            ShouldUseOverlayLayer = true, TakesFocusFromNativeControl = false,
            Child = new FlyoutPresenter { Content = panel, Focusable = false }
        };
        LogicalChildren.Add(_popup);
        DetachedFromVisualTree += (_, _) => CloseResults();
    }

    private static Product? OptionAt(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as Product;

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(_results).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            _shownEdit is not { } edit || OptionAt(e.Source) is not { } option) return;
        _press = new ResultPress(e.Pointer, edit, edit.QueryGeneration, option);
        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_press is not { } press || !ReferenceEquals(press.Pointer, e.Pointer) ||
            e.GetCurrentPoint(_results).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonReleased) return;
        _press = null;
        e.Handled = true;
        if (ReferenceEquals(_shownEdit, press.Edit) && press.Edit.QueryGeneration == press.Generation &&
            ReferenceEquals(press.Option, OptionAt(e.Source)))
            Chosen?.Invoke(press.Option);
    }

    internal void ShowResults(ProductEditSession edit)
    {
        if (!edit.IsPopupOpen || TopLevel.GetTopLevel(this) is null)
        {
            CloseResults();
            return;
        }
        _shownEdit = edit;
        _results.ItemsSource = edit.Items;
        _results.SelectedItem = edit.Highlighted;
        if (edit.Highlighted is not null) _results.ScrollIntoView(edit.Highlighted);
        _status.Text = edit.SearchStatus;
        _status.IsVisible = _status.Text.Length != 0;
        _popup.IsOpen = true;
    }

    internal void CloseResults()
    {
        _press = null;
        _shownEdit = null;
        _popup.IsOpen = false;
        _results.ItemsSource = null;
    }
}
