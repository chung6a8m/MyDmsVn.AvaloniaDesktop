using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Data;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.Client.Core.Reads;
using Avalonia.Interactivity;
using MyDmsVn.AvaloniaDesktop.Workspace;

namespace MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;

internal sealed partial class ReceiptEditorView : UserControl
{
    private readonly ReceiptEditorViewModel _editor = null!;
    private readonly DocumentGridView _lines = null!;

    public ReceiptEditorView() => InitializeComponent();

    public ReceiptEditorView(ReceiptEditorViewModel editor) : this()
    {
        _editor = editor;
        DataContext = editor;
        _lines = CreateGrid(editor.Lines, editor);
        _lines.Grid.Bind(DataGrid.IsReadOnlyProperty, new Binding("!CanEdit") { Source = editor });
        LinesHost.Content = _lines;
        editor.CommitGridEdit = _lines.TryCommitEditing;
        editor.CaptureGridEdit = _lines.FinishLocalSnapshot;
        editor.ResetProductLookup = _lines.ResetProductEditing;
        editor.ConfirmPostIntent = ConfirmPostIntentAsync;
    }

    internal static DocumentGridView CreateGrid(ObservableCollection<ReceiptLineViewModel> lines, IProductReader products) =>
        new(lines, lines, products, ConfigureColumns, "Receipt", "Dòng nhập hàng");

    private static void ConfigureColumns(DataGrid grid)
    {
        DocumentGridColumns.EnableNestedEditing(grid);
        DocumentGridColumns.Add(grid, new ProductLookupColumn(), "Sản phẩm", 120,
            nameof(ReceiptLineViewModel.ProductText), (ReceiptLineViewModel row) => row.ProductText, editable: true);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Đơn vị", 100,
            nameof(ReceiptLineViewModel.Unit), (ReceiptLineViewModel row) => row.Unit);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Số lượng", 130,
            nameof(ReceiptLineViewModel.Quantity), (ReceiptLineViewModel row) => row.Quantity, editable: true);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Đơn giá vốn", 150,
            nameof(ReceiptLineViewModel.UnitCost), (ReceiptLineViewModel row) => row.UnitCost, editable: true);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Tên sản phẩm", 250,
            nameof(ReceiptLineViewModel.ProductName), (ReceiptLineViewModel row) => row.ProductName);
    }

    private void AddLine(object? sender, RoutedEventArgs e)
    {
        if (!_lines.TryCommitEditing() || _editor.Lines.Count >= 200)
            return;
        _editor.AddLine();
        if (_editor.Lines.LastOrDefault() is { } line)
            _lines.BeginProductEdit(line);
    }

    private void RemoveLine(object? sender, RoutedEventArgs e)
    {
        var line = _lines.SelectedLine as ReceiptLineViewModel;
        _lines.ResetEditing();
        _editor.RemoveLine(line);
    }

    private void MoveLineUp(object? sender, RoutedEventArgs e) => MoveLine(-1);
    private void MoveLineDown(object? sender, RoutedEventArgs e) => MoveLine(1);

    private void MoveLine(int offset)
    {
        if (_lines.TryCommitEditing() && _lines.SelectedLine is ReceiptLineViewModel line && _editor.MoveLine(line, offset))
            _lines.SelectLine(line);
    }

    private Task<bool> ConfirmPostIntentAsync() =>
        TopLevel.GetTopLevel(this) is Window owner
            ? new DiscardDialog("PostReceipt", "PostReceiptQuestion", "PostReceipt").ShowDialog<bool>(owner)
            : Task.FromResult(false);

    private async void ReloadServer(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || !_editor.CanReload ||
            !await new DiscardDialog("ConfirmClose", "ReloadReceiptQuestion", "ReloadReceipt").ShowDialog<bool>(owner))
            return;
        _lines.ResetEditing();
        await _editor.ReloadServerAsync();
    }
}
