using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using GridLookupDock.Spike.Workspace;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class EditorFocusContinuityTests(ITestOutputHelper output)
{
    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, "vi-VN", true, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, "en-US", true, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, "vi-VN", true, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, "en-US", true, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, "vi-VN", false, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, "vi-VN", true, false)]
    public void GiftReverseThenImmediateDigitEditsPrice(DataGridVisualLayoutMode mode, string culture,
        bool warmPrice, bool toggle)
    {
        using var screen = new Screen(mode, culture, 2);
        var line = screen.Lines[0];
        string price = culture == "vi-VN" ? "1,25" : "1.25";
        screen.Open(0, warmPrice ? 3 : 4);
        TextBox? initialEditor = null;
        if (warmPrice)
        {
            initialEditor = screen.Editor;
            initialEditor.SelectAll();
            screen.Window.KeyTextInput(price);
            screen.Key(Key.Tab);
            screen.Pump();
            Assert.Equal((1.25m, 1), (line.UnitPrice.Value, line.UnitPrice.CommitCount));
        }
        Assert.IsType<CheckBox>(screen.Focus);
        if (toggle) screen.Key(Key.Space);
        screen.Key(Key.Tab, RawInputModifiers.Shift);
        screen.Window.KeyTextInput("7");
        screen.Pump();

        var editor = screen.Editor;
        output.WriteLine($"row={line.LineId} focus={screen.Focus?.GetType().Name} sameEditor={ReferenceEquals(editor, initialEditor)} raw={line.UnitPriceText} caret={editor.CaretIndex} selection={editor.SelectionStart},{editor.SelectionEnd} gift={line.Gift} commits={line.UnitPrice.CommitCount}");
        Assert.Same(screen.Grid.Columns[3], screen.Grid.CurrentColumn);
        Assert.Same(line, screen.Grid.SelectedItem);
        Assert.Same(line, editor.DataContext);
        Assert.Same(editor, screen.Focus);
        var expected = warmPrice ? "7" : "07";
        Assert.Equal((expected, expected, expected.Length, expected.Length, expected.Length), (line.UnitPriceText, editor.Text, editor.SelectionStart, editor.SelectionEnd, line.UnitPrice.Caret));
        Assert.Equal((toggle, warmPrice ? 1 : 0, 0), (line.Gift, line.UnitPrice.CommitCount, line.Qty.CommitCount));
        Assert.Equal((true, 0, 0), (screen.Lines[1].Gift, screen.Lines[1].UnitPrice.CommitCount, screen.Lines[1].Qty.CommitCount));
    }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, false, false)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, true, false)]
    [InlineData(DataGridVisualLayoutMode.Nested, false, false)]
    [InlineData(DataGridVisualLayoutMode.Nested, true, false)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, false, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, true, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, false, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, true, true)]
    public void ReturningVerticalThumbThenImmediateDigitReplacesActiveSelection(DataGridVisualLayoutMode mode,
        bool combined, bool gradual)
    {
        using var screen = new Screen(mode, "vi-VN", 500);
        var rowIndex = gradual ? 4 : 0;
        var line = screen.Lines[rowIndex];
        screen.Open(rowIndex, 2);
        var before = screen.Editor;
        before.SelectAll();
        screen.Window.KeyTextInput("-23");
        before.SelectionStart = 1;
        before.SelectionEnd = 3;
        Assert.Equal("23", before.SelectedText);
        var scroll = screen.Scroll;
        if (combined)
        {
            screen.Drag(Orientation.Horizontal, 100);
            screen.Pump();
        }
        var heldX = scroll.Offset.X;
        Assert.Equal(combined, heldX > 0);
        screen.Drag(Orientation.Vertical, 100, gradual);
        screen.Pump();
        var away = new GridProbe(screen.Grid, screen.Lines).Snapshot();
        Assert.True(away.FirstSlot > rowIndex);
        Assert.Equal(heldX, scroll.Offset.X, 3);
        output.WriteLine($"away first={away.FirstSlot} focus={screen.Focus?.GetType().Name} offset={scroll.Offset} attached={TopLevel.GetTopLevel(before) is not null} visible={before.IsEffectivelyVisible}");
        if (combined)
        {
            screen.Drag(Orientation.Horizontal, -100);
            screen.Pump();
            Assert.Equal(0, scroll.Offset.X);
            Assert.True(new GridProbe(screen.Grid, screen.Lines).Snapshot().FirstSlot > 0);
        }
        screen.Drag(Orientation.Vertical, -100);
        screen.Window.KeyTextInput("7");
        screen.Pump();

        var editor = screen.Editor;
        output.WriteLine($"back row={line.LineId} focus={screen.Focus?.GetType().Name} sameEditor={ReferenceEquals(editor, before)} offset={scroll.Offset} raw={line.QtyText} selection={editor.SelectionStart},{editor.SelectionEnd} commits={line.Qty.CommitCount}");
        Assert.Equal(default(Vector), scroll.Offset);
        Assert.Same(editor, screen.Focus);
        Assert.Same(line, screen.Grid.SelectedItem);
        Assert.Same(line, editor.DataContext);
        Assert.Same(screen.Grid.Columns[2], screen.Grid.CurrentColumn);
        Assert.Equal(("-7", "-7", 2, 2, 2, 2), (editor.Text, line.QtyText, editor.CaretIndex, line.Qty.Caret, editor.SelectionStart, editor.SelectionEnd));
        Assert.Equal((1m, 0, false, 0), (line.Qty.Value, line.Qty.CommitCount, line.Gift, line.UnitPrice.CommitCount));
        Assert.Equal((true, 0, 0), (screen.Lines[1].Gift, screen.Lines[1].Qty.CommitCount, screen.Lines[1].UnitPrice.CommitCount));
    }


    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, false)]
    [InlineData(DataGridVisualLayoutMode.Nested, false)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, true)]
    public void VerticalThumbWithoutMovementRespectsInputOwner(DataGridVisualLayoutMode mode, bool cancelToLookup)
    {
        using var screen = new Screen(mode, "vi-VN", 500);
        screen.Open(4, 2);
        var editor = screen.Editor;
        editor.SelectAll();
        screen.Window.KeyTextInput("-23");
        editor.SelectionStart = 1;
        editor.SelectionEnd = 3;
        var start = screen.ThumbCenter(Orientation.Vertical);
        IPointer? pointer = null;
        screen.Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        screen.Window.MouseMove(start);
        screen.Window.MouseDown(start, MouseButton.Left);
        if (cancelToLookup)
        {
            Assert.True(screen.Lookup.Focus());
            Assert.NotNull(pointer?.Captured);
            pointer.Capture(null);
        }
        screen.Window.MouseUp(start, MouseButton.Left);
        screen.Window.KeyTextInput("7");
        Assert.Equal(0, screen.Scroll.Offset.Y);
        Assert.Equal(0, screen.Lines[4].Qty.CommitCount);
        if (cancelToLookup)
        {
            Assert.Same(screen.Lookup, screen.Focus);
            Assert.Equal("7", screen.Lookup.Text);
            Assert.Equal("-23", screen.Lines[4].QtyText);
        }
        else
        {
            Assert.Same(editor, screen.Focus);
            Assert.Equal(("-7", 2), (editor.Text, editor.CaretIndex));
        }
    }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, false)]
    [InlineData(DataGridVisualLayoutMode.Nested, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, false)]
    public void WheelReturnPreservesImmediateInput(DataGridVisualLayoutMode mode, bool vertical)
    {
        using var screen = new Screen(mode, "vi-VN", 500);
        screen.Open(0, 2);
        var editor = screen.Editor;
        editor.SelectAll();
        screen.Window.KeyTextInput("-23");
        editor.SelectionStart = 1;
        editor.SelectionEnd = 3;
        var delta = vertical ? new Vector(0, -20) : new Vector(-20, 0);
        screen.Wheel(delta);
        screen.Pump();
        var away = new GridProbe(screen.Grid, screen.Lines).Snapshot();
        if (vertical) Assert.True(away.FirstSlot > 0 && away.Offset.X == 0);
        else Assert.True(away.FirstSlot == 0 && away.Offset.X > 0);
        screen.Wheel(-delta);
        screen.Window.KeyTextInput("7");
        screen.Pump();

        var line = screen.Lines[0];
        output.WriteLine($"back row={line.LineId} focus={screen.Focus?.GetType().Name} sameEditor={ReferenceEquals(editor, screen.Editor)} offset={screen.Scroll.Offset} raw={line.QtyText} selection={editor.SelectionStart},{editor.SelectionEnd} commits={line.Qty.CommitCount}");
        Assert.Same(screen.Editor, screen.Focus);
        Assert.Same(line, screen.Editor.DataContext);
        Assert.Equal(default(Vector), screen.Scroll.Offset);
        Assert.Equal(("-7", 2, 1m, 0, false), (line.QtyText, line.Qty.Caret, line.Qty.Value, line.Qty.CommitCount, line.Gift));
    }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized)]
    [InlineData(DataGridVisualLayoutMode.Nested)]
    public void HorizontalThumbAndResizePreserveSelection(DataGridVisualLayoutMode mode)
    {
        using var screen = new Screen(mode, "vi-VN", 500);
        screen.Open(0, 2);
        var editor = screen.Editor;
        editor.SelectAll();
        screen.Window.KeyTextInput("-23");
        editor.SelectionStart = 1;
        editor.SelectionEnd = 3;
        screen.Drag(Orientation.Horizontal, 100);
        screen.Pump();
        Assert.True(screen.Scroll.Offset.X > 0);
        Assert.Equal(0, screen.Scroll.Offset.Y);
        screen.Drag(Orientation.Horizontal, -100);
        screen.Window.Width = 780;
        screen.Grid.Columns[0].Width = new DataGridLength(160);
        screen.Pump();
        Assert.Equal("23", editor.SelectedText);
        screen.Window.KeyTextInput("7");
        Assert.Same(editor, screen.Focus);
        Assert.Same(screen.Lines[0], editor.DataContext);
        Assert.Equal(default(Vector), screen.Scroll.Offset);
        Assert.Equal(("-7", 2, 0), (screen.Lines[0].QtyText, editor.CaretIndex, screen.Lines[0].Qty.CommitCount));
    }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized)]
    [InlineData(DataGridVisualLayoutMode.Nested)]
    public void ClampedAndSmallWheelLeaveVisibleComposingEditorFocused(DataGridVisualLayoutMode mode)
    {
        using var screen = new Screen(mode, "vi-VN", 500);
        screen.Open(4, 2);
        var editor = screen.Editor;
        var presenter = editor.GetVisualDescendants().OfType<TextPresenter>().Single();
        presenter.PreeditText = "đ";
        var line = screen.Lines[4];
        Assert.True(line.Qty.IsComposing);
        var focusLosses = 0;
        editor.LostFocus += (_, _) => focusLosses++;
        screen.Wheel(new Vector(0, 1));
        screen.Pump();
        Assert.Equal(0, screen.Scroll.Offset.Y);
        screen.Wheel(new Vector(0, -1));
        screen.Pump();
        Assert.True(screen.Scroll.Offset.Y > 0);
        Assert.Same(editor, screen.Focus);
        Assert.Same(line, editor.DataContext);
        Assert.Equal(("đ", true, 0, 0), (presenter.PreeditText, line.Qty.IsComposing, line.Qty.CommitCount, focusLosses));
    }

    public enum FocusDestination { Lookup, OtherDocument, OtherWindow, CloseDocument }

    [AvaloniaTheory]
    [InlineData(FocusDestination.Lookup)]
    [InlineData(FocusDestination.OtherDocument)]
    [InlineData(FocusDestination.OtherWindow)]
    [InlineData(FocusDestination.CloseDocument)]
    public void ScrolledDraftRespectsNextFocusOwner(FocusDestination destination)
    {
        var window = new MainWindow(LaunchOptions.Default);
        Window? otherWindow = null;
        try
        {
            window.Show();
            Pump();
            var dock = window.GetVisualDescendants().OfType<DockControl>().Single();
            var factory = Assert.IsType<DockFactory>(dock.Factory);
            var current = factory.Documents.Values.Single(d => d.Session.Lines.Count == 10_000);
            var other = factory.Documents.Values.Single(d => d != current);
            var line = current.Session.Lines[0];
            var grid = window.GetVisualDescendants().OfType<SalesGridView>().Single(v => v.IsEffectivelyVisible).Grid;
            var scroll = grid.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.TemplatedParent == grid);
            grid.SelectedItem = line;
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Pump();
            var editor = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
            editor.SelectAll();
            window.KeyTextInput("-");
            var point = grid.TranslatePoint(new Point(420, 200), window)!.Value;
            window.MouseWheel(point, new Vector(0, -30));
            Pump();
            Assert.True(new GridProbe(grid, current.Session.Lines).Snapshot().FirstSlot > 0);
            TextBox receiver;
            if (destination == FocusDestination.OtherWindow)
            {
                receiver = new TextBox();
                otherWindow = new Window { Width = 300, Height = 100, Content = receiver };
                otherWindow.Show();
                otherWindow.Activate();
                Assert.True(receiver.Focus());
            }
            else
            {
                if (destination == FocusDestination.OtherDocument) factory.SetActiveDockable(other);
                if (destination == FocusDestination.CloseDocument) factory.CloseDockable(current);
                Pump();
                var docView = window.GetVisualDescendants().OfType<SalesDocumentView>().Single(v => v.IsEffectivelyVisible);
                var button = docView.FindControl<Button>("FindProduct")!;
                var flyout = Assert.IsType<Flyout>(button.Flyout);
                flyout.ShowAt(button);
                Pump();
                receiver = Assert.IsType<ProductLookupView>(flyout.Content).FindControl<TextBox>("ProductFilter")!;
            }
            Assert.True(receiver.IsFocused);
            scroll.Offset = default;
            Pump();
            Assert.True(receiver.IsFocused);
            TopLevel.GetTopLevel(receiver)!.KeyTextInput("trà");
            Assert.Equal("trà", receiver.Text);
            Assert.Equal(("-", 0, 1m), (line.QtyText, line.Qty.CommitCount, line.Qty.Value));
            Assert.Equal(destination == FocusDestination.CloseDocument, current.Session.IsDisposed);
        }
        finally
        {
            otherWindow?.Close();
            window.Close();
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }

    private sealed class Screen : IDisposable
    {
        public ObservableCollection<SalesLineVm> Lines { get; }
        public DataGrid Grid { get; }
        public Window Window { get; }
        public TextBox Lookup { get; } = new() { Name = "Lookup" };
        public IInputElement? Focus => Window.FocusManager!.GetFocusedElement();
        public TextBox Editor => Grid.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsEffectivelyVisible);
        public ScrollViewer Scroll => Grid.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.TemplatedParent == Grid);

        public Screen(DataGridVisualLayoutMode mode, string culture, int count)
        {
            Lines = new(Enumerable.Range(0, count).Select(i => new SalesLineVm(101, "Gói", gift: i % 2 == 1,
                culture: CultureInfo.GetCultureInfo(culture))));
            var view = new SalesGridView(Lines, mode);
            Grid = view.Grid;
            var panel = new DockPanel();
            DockPanel.SetDock(Lookup, Avalonia.Controls.Dock.Top);
            panel.Children.Add(Lookup);
            panel.Children.Add(view);
            Window = new Window { Width = 850, Height = 400, Content = panel };
            Window.Show();
            Pump();
        }

        public void Open(int row, int column)
        {
            Grid.SelectedItem = Lines[row];
            Grid.CurrentColumn = Grid.Columns[column];
            Grid.Focus();
            Key(Avalonia.Input.Key.F2);
            Pump();
        }

        public void Key(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.KeyPress(key, modifiers, PhysicalKey.None, null);
            Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        }

        public void Wheel(Vector delta)
        {
            var point = Grid.TranslatePoint(new Point(410, 200), Window)!.Value;
            Window.MouseWheel(point, delta);
        }

        public Point ThumbCenter(Orientation orientation)
        {
            var bar = Scroll.GetVisualDescendants().OfType<ScrollBar>()
                .Single(b => b.Orientation == orientation && b.TemplatedParent == Scroll);
            var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
            return thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), Window)!.Value;
        }

        public void Drag(Orientation orientation, double distance, bool gradual = false)
        {
            var start = ThumbCenter(orientation);
            var end = start + (orientation == Orientation.Vertical ? new Vector(0, distance) : new Vector(distance, 0));
            Window.MouseMove(start);
            Window.MouseDown(start, MouseButton.Left);
            if (gradual)
            {
                Window.MouseMove(start + new Vector(0, 1));
                Pump();
                var early = new GridProbe(Grid, Lines).Snapshot();
                Assert.InRange(early.FirstSlot, 1, 4);
            }
            Window.MouseMove(end);
            Window.MouseUp(end, MouseButton.Left);
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        public void Dispose() => Window.Close();
    }
}
