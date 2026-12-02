using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDmsVn.AvaloniaDesktop.Workspace;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed partial class SalesEditorView : UserControl
{
    private readonly SalesEditorViewModel _editor = null!;
    private readonly SalesGridView _lines = null!;

    public SalesEditorView() => InitializeComponent();

    public SalesEditorView(SalesEditorViewModel editor) : this()
    {
        _editor = editor;
        DataContext = editor;
        _lines = new SalesGridView(editor.Lines, editor);
        LinesHost.Content = _lines;
        editor.CommitGridEdit = _lines.TryCommitEditing;
        editor.ResetProductLookup = _lines.ResetProductEditing;
        editor.ConfirmPostIntent = ConfirmPostIntentAsync;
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
        var line = _lines.SelectedLine;
        _lines.ResetEditing();
        _editor.RemoveLine(line);
    }

    private void MoveLineUp(object? sender, RoutedEventArgs e) => MoveLine(-1);
    private void MoveLineDown(object? sender, RoutedEventArgs e) => MoveLine(1);

    private void MoveLine(int offset)
    {
        if (_lines.TryCommitEditing() && _lines.SelectedLine is { } line && _editor.MoveLine(line, offset))
            _lines.SelectLine(line);
    }

    private Task<bool> ConfirmPostIntentAsync() =>
        TopLevel.GetTopLevel(this) is Window owner
            ? new DiscardDialog("PostSale", "PostSaleQuestion", "PostSale").ShowDialog<bool>(owner)
            : Task.FromResult(false);

    private async void ReloadServer(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || !_editor.CanReload ||
            !await new DiscardDialog("ConfirmClose", "ReloadSaleQuestion", "ReloadSale").ShowDialog<bool>(owner))
            return;
        _lines.ResetEditing();
        await _editor.ReloadServerAsync();
    }
}
