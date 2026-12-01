using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Views;

public partial class SalesGridView : UserControl
{
    private TextBox? _editor;
    private TextPresenter? _presenter;
    private EditCellController? _cell;
    private SalesLineVm? _row;
    public DataGrid Grid => SalesGrid;

    public SalesGridView() : this([]) { }

    public SalesGridView(ObservableCollection<SalesLineVm> lines)
    {
        InitializeComponent();
        for (var column = SalesGrid.Columns.Count + 1; column <= 40; column++)
        {
            SalesGrid.Columns.Add(new DataGridTextColumn
            {
                Header = $"Cột thử {column}",
                Binding = new ReflectionBinding(nameof(SalesLineVm.ProductId)) { Mode = BindingMode.OneWay },
                Width = new DataGridLength(120),
                IsReadOnly = true
            });
        }
        SalesGrid.ItemsSource = lines;
        SalesGrid.PreparingCellForEdit += Prepare;
        SalesGrid.CellEditEnding += ValidateEdit;
        SalesGrid.CellEditEnded += EndEdit;
        // Dock can detach this view before a recycled TextBox resets to its old display binding.
        DetachedFromVisualTree += (_, _) => DisconnectEditor();
        AddHandler(KeyDownEvent, OnEditorKey, RoutingStrategies.Tunnel);
    }

    private void Prepare(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        DisconnectEditor();
        if (e.Row.DataContext is not SalesLineVm row) return;
        AutomationProperties.SetName(e.EditingElement, $"{e.Column.Header} · {row.ProductId}");
        AutomationProperties.SetAutomationId(e.EditingElement, $"Sales-{row.LineId:N}-{e.Column.DisplayIndex}");

        if (e.EditingElement is not TextBox editor) return;
        _row = row;
        _cell = ReferenceEquals(e.Column, SalesGrid.Columns[2]) ? row.Qty : row.UnitPrice;
        _editor = editor;
        KeyboardNavigation.SetTabNavigation(editor, KeyboardNavigationMode.None);
        if (_cell.IsEditing)
        {
            editor.Text = _cell.RawText;
            editor.SelectionStart = editor.SelectionEnd = editor.CaretIndex = _cell.Caret;
            _cell.UpdateRaw(_cell.RawText, _cell.Caret, false);
        }
        else
        {
            _cell.Begin(_cell.RawText, editor.CaretIndex);
        }

        editor.Loaded += OnEditorLoaded;
        ObservePresenter(editor);
        editor.PropertyChanged += EditorChanged;
    }

    private void OnEditorLoaded(object? sender, RoutedEventArgs e) => ObservePresenter((TextBox)sender!);

    private void ObservePresenter(TextBox editor)
    {
        if (_presenter is not null) _presenter.PropertyChanged -= EditorChanged;
        _presenter = editor.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if (_presenter is not null) _presenter.PropertyChanged += EditorChanged;
    }

    private void EditorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty || e.Property == TextBox.CaretIndexProperty ||
            e.Property == TextPresenter.PreeditTextProperty || e.Property == TextPresenter.PreeditTextCursorPositionProperty)
            ReadEditor();
    }

    private void ReadEditor()
    {
        if (_editor is null || _cell is not { IsEditing: true } || !ReferenceEquals(_editor.DataContext, _row))
            return;
        var text = _editor.Text ?? "";
        if (_presenter?.PreeditText is { Length: > 0 } preedit)
        {
            // TextBox.Text excludes the IME candidate. Preserve its pending replacement and caret
            // so a new native window can reopen it as an uncommitted local edit.
            var start = Math.Clamp(Math.Min(_editor.SelectionStart, _editor.SelectionEnd), 0, text.Length);
            var end = Math.Clamp(Math.Max(_editor.SelectionStart, _editor.SelectionEnd), start, text.Length);
            var cursor = Math.Clamp(_presenter.PreeditTextCursorPosition ?? preedit.Length, 0, preedit.Length);
            _cell.UpdateRaw(string.Concat(text.AsSpan(0, start), preedit, text.AsSpan(end)), start + cursor, true);
        }
        else
        {
            _cell.UpdateRaw(text, _editor.CaretIndex, false);
        }
    }

    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (_editor is null || !_editor.IsKeyboardFocusWithin || _row is null || _cell is null) return;
        if (e.Key is not (Key.Enter or Key.Tab or Key.Escape)) return;
        ReadEditor();
        // Keep invalid navigation inside the editor before the grid's deferred lost-focus handler.
        if (_cell.IsComposing || (e.Key != Key.Escape && _cell.Validate(_row.Culture, out _) == EditResult.Invalid))
            e.Handled = true;
    }

    private void ValidateEdit(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (_cell is null || _row is null || !ReferenceEquals(e.EditingElement, _editor)) return;
        ReadEditor();
        if (e.EditAction == DataGridEditAction.Commit && _cell.Validate(_row.Culture, out _) != EditResult.Committed)
        {
            e.Cancel = true;
            _editor?.Focus();
            return;
        }
        // The grid may recycle/reset the TextBox before CellEditEnded. Keep that reset out of the draft.
        DisconnectEditor();
    }

    private void EndEdit(object? sender, DataGridCellEditEndedEventArgs e)
    {
        if (e.Row.DataContext is not SalesLineVm row) return;
        var cell = ReferenceEquals(e.Column, SalesGrid.Columns[2]) ? row.Qty :
            ReferenceEquals(e.Column, SalesGrid.Columns[3]) ? row.UnitPrice : null;
        if (cell is null) return;
        if (e.EditAction == DataGridEditAction.Cancel) cell.Cancel();
        else cell.Commit(row.Culture);
        row.RefreshDisplay(cell);
    }

    private void DisconnectEditor()
    {
        if (_editor is not null)
        {
            _editor.Loaded -= OnEditorLoaded;
            _editor.PropertyChanged -= EditorChanged;
        }
        if (_presenter is not null) _presenter.PropertyChanged -= EditorChanged;
        _editor = null;
        _presenter = null;
        _cell = null;
        _row = null;
    }
}
