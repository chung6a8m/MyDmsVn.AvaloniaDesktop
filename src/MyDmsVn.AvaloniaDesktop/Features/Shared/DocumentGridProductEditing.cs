using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

internal partial class DocumentGridView
{
    private ProductLookupTextBox? _productEditor;
    private ProductEditSession? _explicitCommit;
    public ProductEditSession? ActiveProductEdit { get; private set; }

    internal void ResetProductEditing()
    {
        if (ActiveProductEdit is null)
            return;
        DisconnectProduct();
        LinesGrid.CancelEdit(DataGridEditingUnit.Cell);
    }

    private void PrepareProduct(IDocumentGridLine row, ProductLookupTextBox editor)
    {
        if (!_lines.Contains(row)) return;
        var edit = new ProductEditSession(row, _products);
        ActiveProductEdit = edit;
        _lineChanges.CollectionChanged += ProductLinesChanged;
        _productEditor = editor;
        editor.Text = edit.PendingText;
        editor.PropertyChanged += OnProductTextChanged;
        editor.Chosen += ChooseProduct;
        editor.LostFocus += ProductLostFocus;
        editor.DetachedFromVisualTree += ProductDetached;
        edit.Changed += RefreshProductResults;
    }

    private void ProductLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (ActiveProductEdit is { } edit && !_lines.Contains(edit.Row))
            ResetEditing();
    }

    private void ProductLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_explicitCommit is null && ReferenceEquals(sender, _productEditor))
            DisconnectProduct();
    }

    private void ProductDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_explicitCommit is null && ReferenceEquals(sender, _productEditor))
            DisconnectProduct();
    }

    private void OnProductTextChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _explicitCommit is not null ||
            ActiveProductEdit is not { } edit || _productEditor is not { } editor ||
            editor.DataContext != edit.Row || edit.PendingText == (editor.Text ?? "")) return;
        _ = edit.SearchAsync(editor.Text ?? "");
    }

    private void RefreshProductResults()
    {
        if (_productEditor is not { } editor || ActiveProductEdit is not { } edit) return;
        if (edit.IsEnded || editor.DataContext != edit.Row)
        {
            DisconnectProduct();
            return;
        }
        editor.ShowResults(edit);
        CellError.Text = edit.Error;
        CellError.IsVisible = edit.Error is not null;
        AutomationProperties.SetHelpText(editor, edit.Error ?? "");
        AutomationProperties.SetAutomationId(CellError, $"Error-{edit.LineId:N}-Product");
    }

    private bool HandleProductKey(KeyEventArgs e)
    {
        if (ActiveProductEdit is not { } edit || _productEditor is not { IsFocused: true } editor ||
            editor.DataContext != edit.Row) return false;
        switch (e.Key)
        {
            case Key.F4 when e.KeyModifiers == KeyModifiers.None:
            case Key.Down when e.KeyModifiers == KeyModifiers.Alt:
                if (!edit.IsPopupOpen) _ = edit.SearchAsync(editor.Text ?? "");
                break;
            case Key.Down:
            case Key.Up:
                if (!edit.IsPopupOpen) return false;
                edit.MoveHighlight(e.Key == Key.Down ? 1 : -1);
                break;
            case Key.Escape:
                if (edit.IsPopupOpen)
                {
                    edit.Reset();
                    editor.Text = edit.PendingText;
                    editor.SelectAll();
                }
                else LinesGrid.CancelEdit(DataGridEditingUnit.Cell);
                break;
            case Key.Enter:
                CompleteProduct(null, 0);
                break;
            case Key.Tab when e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift:
                CompleteProduct(null, e.KeyModifiers == KeyModifiers.Shift ? -1 : 1);
                break;
            default:
                return false;
        }
        e.Handled = true;
        return true;
    }

    private void ChooseProduct(Product option) => CompleteProduct(option, 0);

    private bool CompleteProduct(Product? option, int step)
    {
        if (_explicitCommit is not null || ActiveProductEdit is not { } edit ||
            _productEditor?.DataContext != edit.Row || !_lines.Contains(edit.Row) || !edit.Stage(option)) return false;
        _explicitCommit = edit;
        try
        {
            return step != 0 && MoveToAdjacentCell(edit.Row, step) || LinesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        }
        finally
        {
            _explicitCommit = null;
        }
    }

    private void EndProduct(DataGridCellEditEndedEventArgs e)
    {
        if (ActiveProductEdit is not { } edit || e.Row.DataContext != edit.Row) return;
        DisconnectProduct(e.EditAction == DataGridEditAction.Commit && ReferenceEquals(edit, _explicitCommit));
    }

    private void DisconnectProduct(bool commit = false)
    {
        if (ActiveProductEdit is not { } edit || _productEditor is not { } editor) return;
        ActiveProductEdit = null;
        _lineChanges.CollectionChanged -= ProductLinesChanged;
        _productEditor = null;
        edit.Changed -= RefreshProductResults;
        editor.PropertyChanged -= OnProductTextChanged;
        editor.Chosen -= ChooseProduct;
        editor.LostFocus -= ProductLostFocus;
        editor.DetachedFromVisualTree -= ProductDetached;
        editor.CloseResults();
        CellError.IsVisible = false;
        AutomationProperties.SetHelpText(editor, "");
        var candidate = edit.Candidate;
        edit.End();
        if (commit && candidate is not null && _lines.Contains(edit.Row))
            edit.Row.ApplyProduct(candidate);
    }
}
