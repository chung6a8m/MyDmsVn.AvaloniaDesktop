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

    private sealed class GridScreen : IDisposable
    {
        public SalesLineVm First { get; } = new(18, "hộp");
        public SalesLineVm Second { get; } = new(18, "hộp", gift: true);
        public SalesGridView View { get; private set; }
        private readonly Window _window;
        public TextBox Editor => View.Grid.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsVisible);

        public GridScreen()
        {
            View = new SalesGridView([First, Second]);
            _window = new Window { Width = 850, Height = 400, Content = View };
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

        public void Press(Key key, RawInputModifiers mods = RawInputModifiers.None)
        {
            _window.KeyPress(key, mods, PhysicalKey.None, null);
            _window.KeyRelease(key, mods, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => _window.Close();
    }
}
