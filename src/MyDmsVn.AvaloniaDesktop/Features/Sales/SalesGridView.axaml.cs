using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed partial class SalesGridView : UserControl
{
    private TextBox? _editor;
    private TextPresenter? _presenter;
    private SalesNumberEditor? _cell;
    private SalesLineViewModel? _row;
    private SalesNumberEditor? _endingCell;
    private ScrollViewer? _selectionScroll;
    private Window? _selectionWindow;
    private Thumb? _verticalThumb;
    private (int Start, int End, int Caret) _scrollSelection;
    private readonly ObservableCollection<SalesLineViewModel> _lines;
    private readonly IProductReader _products;
    private bool _committingFromToolbar;

    public DataGrid Grid => SalesGrid;
    public SalesLineViewModel? SelectedLine => SalesGrid.SelectedItem as SalesLineViewModel;

    public SalesGridView(ObservableCollection<SalesLineViewModel> lines, IProductReader products)
    {
        _lines = lines;
        _products = products;
        InitializeComponent();
        SalesGridRendering.Configure(SalesGrid);
        SalesGrid.ItemsSource = lines;
        SalesGrid.PreparingCellForEdit += Prepare;
        SalesGrid.CellEditEnding += ValidateEdit;
        SalesGrid.CellEditEnded += EndEdit;
        // Dock can detach this view before a recycled TextBox resets to its old display binding.
        DetachedFromVisualTree += (_, _) => DisconnectEditor();
        AddHandler(Thumb.DragStartedEvent, OnThumbDragStarted, handledEventsToo: true);
        AddHandler(Thumb.DragCompletedEvent, OnThumbDragCompleted, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnGridWheel, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnGridWheelCompleted, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnEditorKey, RoutingStrategies.Tunnel);
    }

    public void SelectLine(SalesLineViewModel row)
    {
        SalesGrid.SelectedItem = row;
        if (SalesGrid.CurrentColumn is { } column)
            SalesGrid.ScrollIntoView(row, column);
    }

    public void BeginProductEdit(SalesLineViewModel row)
    {
        if (!_lines.Contains(row))
            return;
        SalesGrid.CurrentColumn = SalesGrid.Columns[0];
        SelectLine(row);
        SalesGrid.Focus();
        SalesGrid.UpdateLayout();
        SalesGrid.BeginEdit();
    }

    public bool TryCommitEditing()
    {
        if (ActiveProductEdit is not null && !CompleteProduct(null, 0))
            return false;
        ReadEditor();
        if (_cell is not null && !_cell.CheckCommit())
        {
            ShowValidation();
            return false;
        }
        // Navigation may have already released the visual editor. Raw text remains in the row,
        // and the Sales use case validates it before submitting.
        if (_lines.Any(row => row.Qty.IsComposing || row.UnitPrice.IsComposing))
            return false;
        _committingFromToolbar = true;
        try
        {
            if (!SalesGrid.CommitEdit(DataGridEditingUnit.Row, true))
                return false;
            foreach (var row in _lines)
            {
                row.Qty.FinishIfValid();
                row.UnitPrice.FinishIfValid();
            }
            return true;
        }
        finally
        {
            _committingFromToolbar = false;
        }
    }

    public void ResetEditing()
    {
        DisconnectEditor();
        _endingCell = null;
        SalesGrid.CancelEdit(DataGridEditingUnit.Row);
    }

    private void Prepare(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        DisconnectEditor();
        _endingCell = null;
        if (e.Row.DataContext is not SalesLineViewModel row) return;
        AutomationProperties.SetName(e.EditingElement, $"{e.Column.Header} · {row.ProductId}");
        AutomationProperties.SetAutomationId(e.EditingElement, $"Sales-{row.LineId:N}-{e.Column.DisplayIndex}");

        if (ReferenceEquals(e.Column, SalesGrid.Columns[0]) && e.EditingElement is ProductLookupTextBox lookup)
        {
            PrepareProduct(row, lookup);
            return;
        }
        if (!(ReferenceEquals(e.Column, SalesGrid.Columns[2]) || ReferenceEquals(e.Column, SalesGrid.Columns[3])) ||
            e.EditingElement is not TextBox editor) return;
        _row = row;
        _cell = ReferenceEquals(e.Column, SalesGrid.Columns[2]) ? row.Qty : row.UnitPrice;
        _editor = editor;
        if (_cell.IsEditing)
        {
            editor.Text = _cell.RawText;
            editor.SelectionStart = editor.SelectionEnd = editor.CaretIndex = _cell.Caret;
            _cell.UpdateRaw(_cell.RawText, _cell.Caret, false);
        }
        else
        {
            _cell.Begin(editor.CaretIndex);
        }

        editor.LosingFocus += OnEditorLosingFocus;
        editor.Loaded += OnEditorLoaded;
        ObservePresenter(editor);
        editor.PropertyChanged += EditorChanged;
        ShowValidation();
    }

    private void OnEditorLoaded(object? sender, RoutedEventArgs e) => ObservePresenter((TextBox)sender!);

    private void OnEditorLosingFocus(object? sender, FocusChangingEventArgs e)
    {
        if (e.NavigationMethod != NavigationMethod.Pointer || e.NewFocusedElement != SalesGrid ||
            _editor?.FindAncestorOfType<ScrollViewer>() is not { } scroll || scroll.TemplatedParent != SalesGrid)
            return;
        var bar = scroll.GetTemplateDescendants().OfType<ScrollBar>().FirstOrDefault(b => b.IsPointerOver);
        if (bar is null) return;
        if (bar.Orientation == Orientation.Horizontal)
        {
            e.TryCancel();
            return;
        }
        // The vertical thumb takes focus before it scrolls. The grid can subsequently hide
        // or detach the TextBox. Remember its selection before TextBox processes LostFocus.
        if (_selectionScroll != scroll) RememberScrollSelection(scroll);
    }

    private void OnThumbDragStarted(object? sender, VectorEventArgs e)
    {
        if (e.Source is not Thumb thumb || thumb.FindAncestorOfType<ScrollBar>() is not
            { Orientation: Orientation.Vertical, TemplatedParent: ScrollViewer scroll } || scroll.TemplatedParent != SalesGrid)
            return;
        if (_selectionScroll is null && _editor?.IsFocused == true) RememberScrollSelection(scroll);
        if (_selectionScroll == scroll) _verticalThumb = thumb;
    }

    private void OnThumbDragCompleted(object? sender, VectorEventArgs e)
    {
        if (_verticalThumb is null || e.Source != _verticalThumb) return;
        _verticalThumb = null;
        // Released thumbs also complete without an offset change (or on capture loss).
        SalesGrid.UpdateLayout();
        RestoreScrollFocus();
    }

    private void OnGridWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y != 0 && e.KeyModifiers != KeyModifiers.Shift && _editor is { IsFocused: true } &&
            _editor.FindAncestorOfType<ScrollViewer>() is { } scroll && scroll.TemplatedParent == SalesGrid)
        {
            RememberScrollSelection(scroll);
        }
    }

    private void OnGridWheelCompleted(object? sender, PointerWheelEventArgs e)
    {
        if (_selectionScroll is null) return;
        // Complete the input event before the next native character, also at scroll limits
        // where no ScrollChanged notification is raised.
        SalesGrid.UpdateLayout();
        RestoreScrollFocus();
    }

    private void RememberScrollSelection(ScrollViewer scroll)
    {
        if (_editor is not null && TopLevel.GetTopLevel(this) is Window window)
        {
            ClearScrollFocus();
            _scrollSelection = (_editor.SelectionStart, _editor.SelectionEnd, _editor.CaretIndex);
            _selectionScroll = scroll;
            _selectionWindow = window;
            scroll.ScrollChanged += OnEditorScroll;
            SalesGrid.LosingFocus += OnGridLosingFocus;
            window.Deactivated += OnWindowDeactivated;
        }
    }

    private void OnGridLosingFocus(object? sender, FocusChangingEventArgs e)
    {
        // The framework must clear focus when it hides/detaches the editing row.
        if (e.NewFocusedElement is not null && e.NewFocusedElement != SalesGrid)
            ClearScrollFocus();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => ClearScrollFocus();

    private void OnEditorScroll(object? sender, ScrollChangedEventArgs e) => RestoreScrollFocus();

    private void RestoreScrollFocus()
    {
        if (_editor?.IsFocused == true)
        {
            if (_verticalThumb is null) ClearScrollFocus();
            return;
        }
        if (_editor is not { } editor || _selectionWindow is not { IsActive: true } window)
            return;
        if (!editor.IsEffectivelyVisible || TopLevel.GetTopLevel(editor) != window)
        {
            // Only move focus after the row actually left the viewport. A clamped or
            // small wheel step must leave native composition and selection untouched.
            if (window.FocusManager?.GetFocusedElement() is null) SalesGrid.Focus();
            return;
        }
        // A thumb can move in several increments while the editing row is still visible.
        // Keep ownership until pointer release, or until an intentional focus transfer.
        if (_verticalThumb is not null || !SalesGrid.IsFocused || editor.DataContext != _row) return;
        var selection = _scrollSelection;
        ClearScrollFocus();
        if (editor.Focus())
        {
            editor.CaretIndex = selection.Caret;
            editor.SelectionStart = selection.Start;
            editor.SelectionEnd = selection.End;
        }
    }

    private void ClearScrollFocus()
    {
        if (_selectionScroll is null) return;
        _selectionScroll.ScrollChanged -= OnEditorScroll;
        SalesGrid.LosingFocus -= OnGridLosingFocus;
        _selectionWindow!.Deactivated -= OnWindowDeactivated;
        _selectionScroll = null;
        _selectionWindow = null;
        _verticalThumb = null;
    }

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
        {
            ReadEditor();
            if (_cell is { HasValidationError: true } && _row is not null)
            {
                _cell.CheckCommit();
                ShowValidation();
            }
        }
    }

    private void ReadEditor()
    {
        if (_editor is null || _cell is not { IsEditing: true } || _row is null ||
            !ReferenceEquals(_editor.DataContext, _row) || !_lines.Contains(_row))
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
        if (HandleProductKey(e)) return;
        if (e.Key is not (Key.Enter or Key.Tab or Key.Escape)) return;
        SalesLineViewModel row;
        if (_editor is { IsKeyboardFocusWithin: true } && _row is not null && _cell is not null)
        {
            row = _row;
            ReadEditor();
            // Keep invalid navigation inside the editor before the grid's deferred lost-focus handler.
            if (_cell.IsComposing || (e.Key != Key.Escape && !_cell.CheckCommit()))
            {
                ShowValidation();
                e.Handled = true;
                return;
            }
        }
        else if (e.Source is CheckBox { DataContext: SalesLineViewModel giftRow })
        {
            row = giftRow;
        }
        else return;

        if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
            e.Handled = MoveToAdjacentCell(row, e.KeyModifiers == KeyModifiers.Shift ? -1 : 1);
    }

    private bool MoveToAdjacentCell(SalesLineViewModel currentRow, int step)
    {
        // Top-level Tab traversal can otherwise leave this editor for the window toolbar.
        var lines = _lines;
        var row = lines.IndexOf(currentRow);
        if (row < 0)
            return false;
        var columns = SalesGrid.Columns.Where(column => column.IsVisible && !column.IsReadOnly)
            .OrderBy(column => column.DisplayIndex).ToArray();
        var next = Array.IndexOf(columns, SalesGrid.CurrentColumn) + step;
        if (next < 0 || next >= columns.Length)
        {
            row += step;
            if (row < 0 || row >= lines.Count) return false;
            next = step > 0 ? 0 : columns.Length - 1;
        }
        if (SalesGrid.CommitEdit(DataGridEditingUnit.Cell, true))
        {
            SalesGrid.SelectedItem = lines[row];
            SalesGrid.CurrentColumn = columns[next];
            SalesGrid.ScrollIntoView(lines[row], columns[next]);
            SalesGrid.Focus();
            // Realize the target cell before its cached editor requests focus.
            SalesGrid.UpdateLayout();
            if (SalesGrid.BeginEdit() && (_editor ?? _productEditor) is { } editor && SalesGrid.IsFocused)
            {
                // Complete the focus transfer only while the grid still owns keyboard input.
                SalesGrid.UpdateLayout();
                if (SalesGrid.IsFocused && editor.DataContext == lines[row] && editor.Focus())
                    editor.SelectAll();
            }
        }
        return true;
    }

    private void ValidateEdit(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (ReferenceEquals(e.Column, SalesGrid.Columns[0])) return;
        if (_cell is null || _row is null || !ReferenceEquals(e.EditingElement, _editor)) return;
        // Recycling a focused Nested row asks the grid to commit while the TextBox is
        // hidden. Preserve that same edit transaction until the row returns.
        if (_selectionScroll is not null && _selectionWindow?.IsActive == true &&
            _selectionWindow.FocusManager?.GetFocusedElement() is null &&
            (!_editor!.IsEffectivelyVisible || TopLevel.GetTopLevel(_editor) is null))
        {
            e.Cancel = true;
            return;
        }
        ReadEditor();
        // Dock host activation fires the grid's LostFocus -> CommitEdit even for an incomplete
        // session. Let it release the visual editor while the line keeps its uncommitted draft.
        if (!SalesGrid.IsKeyboardFocusWithin && !_committingFromToolbar)
        {
            DisconnectEditor();
            return;
        }
        if (e.EditAction == DataGridEditAction.Commit && !_cell.CheckCommit())
        {
            ShowValidation();
            e.Cancel = true;
            _editor?.Focus();
            return;
        }
        _endingCell = _cell;
        // The grid may recycle/reset the TextBox before CellEditEnded. Keep that reset out of the draft.
        DisconnectEditor();
    }

    private void EndEdit(object? sender, DataGridCellEditEndedEventArgs e)
    {
        if (ReferenceEquals(e.Column, SalesGrid.Columns[0]))
        {
            EndProduct(e);
            return;
        }
        if (e.Row.DataContext is not SalesLineViewModel row) return;
        var cell = ReferenceEquals(e.Column, SalesGrid.Columns[2]) ? row.Qty :
            ReferenceEquals(e.Column, SalesGrid.Columns[3]) ? row.UnitPrice : null;
        if (cell is null || !ReferenceEquals(cell, _endingCell)) return;
        _endingCell = null;
        cell.Finish(cancel: e.EditAction == DataGridEditAction.Cancel);
    }

    private void ShowValidation()
    {
        if (_editor is null || _row is null || _cell is null) return;
        if (_cell.HasValidationError)
        {
            var quantity = ReferenceEquals(_cell, _row.Qty);
            var field = quantity ? "Số lượng" : "Đơn giá";
            var rule = quantity ? "lớn hơn 0 và tối đa 99999999999999" : "từ 0 đến 999999999999999";
            var separator = _row.Culture.NumberFormat.NumberDecimalSeparator;
            var index = _lines.IndexOf(_row) + 1;
            CellError.Text = $"Dòng {index} · {field}: nhập số {rule}{separator}9999, tối đa 4 chữ số thập phân.";
            AutomationProperties.SetAutomationId(CellError, $"Error-{_row.LineId:N}-{(quantity ? "Qty" : "UnitPrice")}");
            AutomationProperties.SetHelpText(_editor, CellError.Text);
            CellError.IsVisible = true;
        }
        else
        {
            AutomationProperties.SetHelpText(_editor, "");
            CellError.IsVisible = false;
        }
    }

    private void DisconnectEditor()
    {
        DisconnectProduct();
        ClearScrollFocus();
        if (_editor is not null)
        {
            AutomationProperties.SetHelpText(_editor, "");
            _editor.LosingFocus -= OnEditorLosingFocus;
            _editor.Loaded -= OnEditorLoaded;
            _editor.PropertyChanged -= EditorChanged;
        }
        if (_presenter is not null) _presenter.PropertyChanged -= EditorChanged;
        CellError.IsVisible = false;
        _editor = null;
        _presenter = null;
        _cell = null;
        _row = null;
    }
}
