using System.Collections.ObjectModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class SalesGridHeadlessTests
{
    [AvaloniaFact]
    public void EnterCommitsExactlyOnceAndMovesDown()
    {
        using var screen = new GridScreen();
        var box = screen.EditQuantity();
        box.Text = "452";
        screen.Press(Key.Enter);
        Assert.Equal((452m, 1), (screen.First.Qty.Value, screen.First.Qty.CommitCount));
        Assert.Same(screen.Second, screen.View.Grid.SelectedItem);
        Assert.Same(screen.View.Grid.Columns[2], screen.View.Grid.CurrentColumn);
    }

    [AvaloniaFact]
    public void TabAndShiftTabMoveBetweenEditableColumns()
    {
        using var screen = new GridScreen();
        screen.EditQuantity().Text = "7";
        screen.Press(Key.Tab);
        Assert.Same(screen.View.Grid.Columns[3], screen.View.Grid.CurrentColumn);
        screen.Editor.Text = "550";
        screen.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Same(screen.View.Grid.Columns[2], screen.View.Grid.CurrentColumn);
        Assert.Equal((7m, 550m, 1, 1), (screen.First.Qty.Value, screen.First.UnitPrice.Value,
            screen.First.Qty.CommitCount, screen.First.UnitPrice.CommitCount));
    }

    [AvaloniaFact]
    public void TabTraversesGiftAndContinuesToProductOnNextRow()
    {
        using var screen = new GridScreen();
        var grid = screen.View.Grid;
        screen.EditQuantity().Text = "2";
        screen.Press(Key.Tab);
        screen.Editor.Text = "250";
        screen.Press(Key.Tab);
        Assert.Same(grid.Columns[4], grid.CurrentColumn);
        screen.Press(Key.Space);
        screen.Press(Key.Tab);

        Assert.Same(screen.Second, grid.SelectedItem);
        Assert.Same(grid.Columns[0], grid.CurrentColumn);
        Assert.True(screen.Editor.IsFocused);
        Assert.True(screen.First.Gift);
        Assert.True(screen.Second.Gift);
        Assert.Equal((2m, 1, 250m, 1), (screen.First.Qty.Value, screen.First.Qty.CommitCount,
            screen.First.UnitPrice.Value, screen.First.UnitPrice.CommitCount));
    }

    [AvaloniaFact]
    public void ShiftTabTraversesProductAndGiftBeforePriceOnPreviousRow()
    {
        using var screen = new GridScreen();
        var grid = screen.View.Grid;
        grid.SelectedItem = screen.Second;
        grid.CurrentColumn = grid.Columns[2];
        grid.Focus();
        screen.Press(Key.F2);
        screen.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Same(screen.Second, grid.SelectedItem);
        Assert.Same(grid.Columns[0], grid.CurrentColumn);
        Assert.True(screen.Editor.IsFocused);
        screen.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Same(screen.First, grid.SelectedItem);
        Assert.Same(grid.Columns[4], grid.CurrentColumn);
        screen.Press(Key.Tab, RawInputModifiers.Shift);

        Assert.Same(screen.First, grid.SelectedItem);
        Assert.Same(grid.Columns[3], grid.CurrentColumn);
        Assert.True(screen.Editor.IsFocused);
        Assert.False(screen.First.Gift);
        Assert.True(screen.Second.Gift);
    }

    [AvaloniaFact]
    public void F2ReopensCachedQuantityEditorOnTheNextDuplicateProductLine()
    {
        using var screen = new GridScreen();
        var grid = screen.View.Grid;
        screen.EditQuantity().Text = "2";
        screen.Press(Key.Enter);
        Assert.Same(screen.Second, grid.SelectedItem);
        screen.Press(Key.F2);
        Assert.Same(screen.Second, screen.Editor.DataContext);
        Assert.True(screen.Editor.IsFocused);
        screen.Editor.SelectAll();
        screen.Type("3");
        Assert.Equal(("2", 1, "3", 0), (screen.First.QtyText, screen.First.Qty.CommitCount,
            screen.Second.QtyText, screen.Second.Qty.CommitCount));
    }

    [AvaloniaFact]
    public void InvalidEnterAndTabKeepFocusThenEscapeRestoresOriginalCaret()
    {
        using var screen = new GridScreen();
        var box = screen.EditQuantity();
        var originalCaret = screen.First.Qty.Caret;
        box.Text = "-";
        box.CaretIndex = 1;
        foreach (var key in new[] { Key.Enter, Key.Tab })
        {
            screen.Press(key);
            Assert.Same(box, screen.Editor);
            Assert.True(box.IsFocused);
            Assert.Equal(("-", 1), (box.Text, box.CaretIndex));
            Assert.Equal(0, screen.First.Qty.CommitCount);
        }
        screen.Press(Key.Escape);
        Assert.Equal(("1", originalCaret, false), (screen.First.QtyText, screen.First.Qty.Caret, screen.First.Qty.IsEditing));
    }

    [AvaloniaFact]
    public void PreeditBlocksEnterUntilInputEndsAndOperatorCommits()
    {
        using var screen = new GridScreen();
        var editor = screen.EditQuantity();
        var presenter = editor.GetVisualDescendants().OfType<TextPresenter>().Single();
        presenter.PreeditText = "đ";
        screen.Press(Key.Enter);
        Assert.True(screen.First.Qty.IsComposing);
        Assert.Same(screen.First, screen.View.Grid.SelectedItem);
        Assert.Same(editor, screen.Editor);
        Assert.Equal(0, screen.First.Qty.CommitCount);
        presenter.PreeditText = null;
        editor.Text = "1,25";
        Assert.False(screen.First.Qty.IsComposing);
        Assert.Equal(0, screen.First.Qty.CommitCount);
        screen.Press(Key.Enter);
        Assert.Equal((1.25m, 1), (screen.First.Qty.Value, screen.First.Qty.CommitCount));
    }

    [AvaloniaFact]
    public void DetachedPreeditRemainsUncommittedDraftWhenEditorIsCreatedAgain()
    {
        using var screen = new GridScreen();
        var editor = screen.EditQuantity();
        editor.Text = "123";
        editor.SelectionStart = 1;
        editor.SelectionEnd = 2;
        var presenter = editor.GetVisualDescendants().OfType<TextPresenter>().Single();
        presenter.PreeditText = "đ";
        presenter.PreeditTextCursorPosition = 1;

        screen.RecreateView();
        Assert.Equal(("1đ3", 2, 1m, 0), (screen.First.QtyText, screen.First.Qty.Caret,
            screen.First.Qty.Value, screen.First.Qty.CommitCount));
        Assert.Throws<InvalidOperationException>(() => SubmittedLines.Capture([screen.First]));
        var resumed = screen.EditQuantity();
        Assert.Equal(("1đ3", 2), (resumed.Text, resumed.CaretIndex));
        screen.Press(Key.Escape);
        Assert.Equal("1", screen.First.QtyText);
    }

    [AvaloniaFact]
    public void RejectedInputShowsAccessibleErrorOnlyForItsLineAndClearsOnCorrectionOrEscape()
    {
        using var screen = new GridScreen();
        var editor = screen.EditQuantity();
        editor.Text = "-";
        screen.Press(Key.Tab);
        var error = screen.View.FindControl<TextBlock>("CellError");
        Assert.NotNull(error);
        Assert.True(error.IsEffectivelyVisible);
        Assert.Contains("Số lượng", error.Text);
        Assert.Contains(screen.First.LineId.ToString("N"), AutomationProperties.GetAutomationId(error));
        Assert.Equal(error.Text, AutomationProperties.GetHelpText(editor));
        Assert.Equal("1", screen.Second.QtyText);
        editor.Text = "2";
        Assert.False(error.IsVisible);
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetHelpText(editor)));
        editor.Text = "-";
        screen.Press(Key.Enter);
        Assert.True(error.IsVisible);
        screen.Press(Key.Escape);
        Assert.False(error.IsVisible);
        Assert.False(screen.Second.Qty.IsEditing);
    }

    [AvaloniaFact]
    public void F2EditorKeepsTabInsideGridWithFocusableToolbar()
    {
        using var screen = new GridScreen();
        var grid = screen.View.Grid;
        grid.SelectedItem = screen.First;
        grid.CurrentColumn = grid.Columns[2];
        Assert.True(grid.Focus());
        screen.Press(Key.F2);
        screen.Editor.SelectAll();
        screen.Type("7,25");
        screen.Press(Key.Tab);
        Assert.Same(grid.Columns[3], grid.CurrentColumn);
        Assert.True(screen.Editor.IsFocused);
        Assert.Equal((7.25m, 1), (screen.First.Qty.Value, screen.First.Qty.CommitCount));
        screen.Editor.SelectAll();
        screen.Type("3");
        screen.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Same(grid.Columns[2], grid.CurrentColumn);
        Assert.True(screen.Editor.IsFocused);
        screen.Editor.SelectAll();
        screen.Type("8");
        screen.Press(Key.Enter);
        Assert.Same(screen.Second, grid.SelectedItem);
        Assert.Equal((8m, 2, 3m, 1), (screen.First.Qty.Value, screen.First.Qty.CommitCount,
            screen.First.UnitPrice.Value, screen.First.UnitPrice.CommitCount));
    }

    [AvaloniaFact]
    public void InvalidEnterOnAppendedLastRowKeepsViewportAndEditorFocus()
    {
        var lines = new ObservableCollection<SalesLineVm>(
            Enumerable.Range(0, 10_000).Select(index => new SalesLineVm(index + 1, "cái")));
        using var screen = new GridScreen(lines);
        var last = new SalesLineVm(2, "hộp");
        lines.Add(last);
        var grid = screen.View.Grid;
        grid.SelectedItem = last;
        grid.CurrentColumn = grid.Columns[2];
        grid.ScrollIntoView(last, grid.CurrentColumn);
        grid.Focus();
        screen.Press(Key.F2);
        screen.Editor.SelectAll();
        screen.Type("7,25");
        screen.Press(Key.Tab);
        screen.Press(Key.Tab, RawInputModifiers.Shift);
        var box = screen.Editor;
        box.SelectAll();
        screen.Type("-");
        var viewport = grid.Bounds;
        screen.Press(Key.Enter);
        Assert.Equal(viewport, grid.Bounds);
        Assert.Same(box, screen.Editor);
        Assert.True(box.IsFocused);
        Assert.Equal(("-", 1, 7.25m, 1), (box.Text, box.CaretIndex, last.Qty.Value, last.Qty.CommitCount));
        screen.Press(Key.Escape);
        Assert.Equal("7,25", last.QtyText);
    }

    private sealed class GridScreen : IDisposable
    {
        public SalesLineVm First { get; } = new(18, "hộp");
        public SalesLineVm Second { get; } = new(18, "hộp", gift: true);
        public SalesGridView View { get; private set; }
        private readonly Window _window;
        public TextBox Editor => View.Grid.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsVisible);

        public GridScreen(ObservableCollection<SalesLineVm>? lines = null)
        {
            View = new SalesGridView(lines ?? [First, Second]);
            var panel = new DockPanel();
            var toolbar = new Button { Content = "Lưu bố cục" };
            DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
            panel.Children.Add(toolbar);
            panel.Children.Add(View);
            _window = new Window { Width = 850, Height = 400, Content = panel };
            _window.Show();
            _window.UpdateLayout();
        }

        public void RecreateView()
        {
            _window.Content = null;
            View = new SalesGridView([First, Second]);
            _window.Content = View;
            _window.UpdateLayout();
        }

        public TextBox EditQuantity()
        {
            View.Grid.SelectedItem = First;
            View.Grid.CurrentColumn = View.Grid.Columns[2];
            View.Grid.Focus();
            Assert.True(View.Grid.BeginEdit());
            Dispatcher.UIThread.RunJobs();
            Assert.True(Editor.Focus());
            return Editor;
        }

        public void Type(string text)
        {
            _window.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        public void Press(Key key, RawInputModifiers mods = RawInputModifiers.None)
        {
            _window.KeyPress(key, mods, PhysicalKey.None, null);
            _window.KeyRelease(key, mods, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            _window.UpdateLayout();
        }

        public void Dispose() => _window.Close();
    }
}
