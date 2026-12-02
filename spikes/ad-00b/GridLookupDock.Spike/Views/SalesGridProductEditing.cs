using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Views;

public partial class SalesGridView
{
    private readonly DocumentSession _session;
    private ProductLookupTextBox? _productEditor;
    private ProductEditSession? _explicitCommit;
    public ProductEditSession? ActiveProductEdit { get; private set; }

    public void AddBlankLine()
    {
        if (_session.IsDisposed || !SalesGrid.CommitEdit(DataGridEditingUnit.Row, true)) return;
        var row = _session.AddLine(0, "");
        SalesGrid.SelectedItem = row;
        SalesGrid.CurrentColumn = SalesGrid.Columns[0];
        SalesGrid.ScrollIntoView(row, SalesGrid.CurrentColumn);
        SalesGrid.Focus();
        SalesGrid.UpdateLayout();
        SalesGrid.BeginEdit();
    }

    private void PrepareProduct(SalesLineVm row, ProductLookupTextBox editor)
    {
        if (_session.BeginProductEdit(row) is not { } edit) return;
        ActiveProductEdit = edit;
        _productEditor = editor;
        editor.Text = edit.PendingText;
        editor.PropertyChanged += OnProductTextChanged;
        editor.Chosen += ChooseProduct;
        editor.LostFocus += ProductLostFocus;
        editor.DetachedFromVisualTree += ProductDetached;
        edit.Changed += RefreshProductResults;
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
                else SalesGrid.CancelEdit(DataGridEditingUnit.Cell);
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

    private void ChooseProduct(ProductOption option) => CompleteProduct(option, 0);

    private void CompleteProduct(ProductOption? option, int step)
    {
        if (_explicitCommit is not null || ActiveProductEdit is not { } edit ||
            _productEditor?.DataContext != edit.Row || !edit.Stage(option)) return;
        _explicitCommit = edit;
        try
        {
            if (step == 0 || !MoveToAdjacentCell(edit.Row, step))
                SalesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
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
        _productEditor = null;
        edit.Changed -= RefreshProductResults;
        editor.PropertyChanged -= OnProductTextChanged;
        editor.Chosen -= ChooseProduct;
        editor.LostFocus -= ProductLostFocus;
        editor.DetachedFromVisualTree -= ProductDetached;
        editor.CloseResults();
        CellError.IsVisible = false;
        AutomationProperties.SetHelpText(editor, "");
        _session.EndProductEdit(edit, commit);
    }
}
