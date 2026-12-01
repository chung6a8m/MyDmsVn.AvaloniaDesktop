using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class VirtualizationHeadlessTests(ITestOutputHelper output)
{
    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized)]
    [InlineData(DataGridVisualLayoutMode.Nested)]
    public void RepeatedScrollMeasuresEachAxisAndRetainedCells(DataGridVisualLayoutMode mode)
    {
        using var fixture = Measure("setup", () => new Fixture(mode));
        Measure("first layout and render tick", () => { fixture.Show(); return true; });
        var scroll = fixture.Scroll;
        var start = Sample("idle");
        Assert.Equal(Enumerable.Range(0, 11), start.VisibleColumns);
        Assert.Equal(fixture.Lines[0].LineId, start.FirstLineId);
        Assert.Equal(40, fixture.Grid.Columns.Count);
        var edge = new Vector(start.Extent.Width - start.Viewport.Width, start.Extent.Height - start.Viewport.Height);
        Assert.True(edge.X > 0 && edge.Y > 0);

        foreach (var (phase, offset) in new[] { ("horizontal", new Vector(edge.X, 0)),
            ("vertical", new Vector(0, edge.Y)), ("combined", edge) })
        {
            GridMetrics? previousEnd = null, previousReturn = null;
            for (int round = 1; round <= 3; round++)
            {
                var end = Move($"{phase} {round} out", offset);
                Assert.Equal(offset.X > 0, end.VisibleColumns.Contains(39));
                Assert.Equal(offset.Y > 0 ? fixture.Lines[^1].LineId : start.LastLineId, end.LastLineId);
                Assert.Equal(offset.Y > 0 ? fixture.Lines.Count - 1 : start.LastSlot, end.LastSlot);
                var returned = Move($"{phase} {round} return", default);
                Assert.Equal((0, start.FirstLineId), (returned.FirstSlot, returned.FirstLineId));
                Assert.Equal(start.VisibleColumns, returned.VisibleColumns);
                if (previousEnd is not null) Assert.Equal(Retention(previousEnd), Retention(end));
                if (previousReturn is not null) Assert.Equal(Retention(previousReturn), Retention(returned));
                previousEnd = end;
                previousReturn = returned;
            }
        }

        GridMetrics Move(string label, Vector offset)
        {
            Measure(label, () => { scroll.Offset = offset; fixture.Pump(); return true; });
            var metrics = Sample(label);
            Assert.Equal(offset, metrics.Offset);
            return metrics;
        }

        GridMetrics Sample(string phase)
        {
            var m = fixture.Probe.Snapshot();
            output.WriteLine($"{phase}: {m.EffectiveBackend} rowless={m.Rowless} logical={m.LogicalRows} " +
                $"slots={m.FirstSlot}..{m.LastSlot} offset={m.Offset} columns=[{string.Join(',', m.VisibleColumns)}] " +
                $"visualRows={m.VisualRows} displayedRows={m.DisplayedRowControls} recycledRows={m.RecycledRows} " +
                $"ownedRows={m.OwnedRows} ownedCells={m.OwnedCells} populated={m.PopulatedCells} " +
                $"visualCells={m.VisualCells} compatibilityCells={m.CompatibilityCells} plans={m.RenderPlanCount}");
            Assert.Equal(10_000, m.TotalRows);
            Assert.InRange(m.LogicalRows, 1, 100);
            Assert.InRange(m.VisibleColumns.Count, 1, 39);
            Assert.True(m.CellsWidth > 0 && m.Viewport.Height > 0);
            Assert.False(m.Fallback);
            Assert.Null(m.Editor);
            if (mode == DataGridVisualLayoutMode.Virtualized)
            {
                Assert.Equal(GridBackend.VirtualSurface, m.EffectiveBackend);
                Assert.True(m.Rowless);
                Assert.Equal((1, 0, 0, 0, 0), (m.SurfaceCount, m.VisualRows, m.OwnedCells, m.PopulatedCells, m.VisualCells));
                Assert.InRange(m.RenderPlanCount, m.VisibleColumns.Count, m.VisibleColumns.Count + 1);
            }
            else
            {
                Assert.Equal(GridBackend.Nested, m.EffectiveBackend);
                Assert.False(m.Rowless);
                Assert.Equal((0, 0), (m.SurfaceCount, m.CompatibilityCells));
                Assert.Equal(m.LogicalRows, m.DisplayedRowControls);
                Assert.True(m.PopulatedCells >= m.LogicalRows * 40);
                Assert.True(m.VisualCells >= m.LogicalRows * 40);
            }
            return m;
        }

        static (int, int, int, int, int) Retention(GridMetrics m) =>
            (m.OwnedRows, m.OwnedCells, m.PopulatedCells, m.VisualRows, m.VisualCells);
    }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized)]
    [InlineData(DataGridVisualLayoutMode.Nested)]
    public void DraggingHorizontalThumbKeepsKeyboardInputInQuantity(DataGridVisualLayoutMode mode)
    {
        using var fixture = new Fixture(mode);
        fixture.Show();
        var grid = fixture.Grid;
        var window = fixture.Window;
        var line = fixture.Lines[0];
        grid.SelectedItem = line;
        grid.CurrentColumn = grid.Columns[2];
        grid.Focus();
        Assert.True(grid.BeginEdit());
        fixture.Pump();
        var editor = fixture.Editor();
        Assert.True(editor.Focus());
        editor.SelectAll();
        window.KeyTextInput("-");
        fixture.Pump();

        var scroll = fixture.Scroll;
        var bar = scroll.GetVisualDescendants().OfType<ScrollBar>()
            .Single(b => b.Orientation == Orientation.Horizontal && b.TemplatedParent == scroll);
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
        DragTo(bar.Bounds.Width);
        Assert.Equal(scroll.Extent.Width - scroll.Viewport.Width, scroll.Offset.X);
        Assert.Contains(39, fixture.Probe.Snapshot().VisibleColumns);
        DragTo(0);
        Assert.Equal(default, scroll.Offset);
        window.KeyTextInput("7");
        fixture.Pump();
        Assert.Equal(("-7", 2, true, 0), (editor.Text, editor.CaretIndex, editor.IsFocused, line.Qty.CommitCount));
        Assert.Same(line, editor.DataContext);

        void DragTo(double destinationX)
        {
            Point center = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
            Point end = bar.TranslatePoint(new Point(destinationX, bar.Bounds.Height / 2), window)!.Value;
            window.MouseMove(center);
            output.WriteLine($"Thumb at {center}, pointer hit {window.InputHitTest(center)}");
            window.MouseDown(center, MouseButton.Left);
            output.WriteLine($"Mouse down: focused={window.FocusManager?.GetFocusedElement()?.GetType().Name}");
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            fixture.Pump();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerticalEditScrollPreservesSelectedLineRawDraftAndCaret(bool combined)
    {
        using var fixture = new Fixture(DataGridVisualLayoutMode.Virtualized);
        fixture.Show();
        var first = fixture.Lines[0];
        var grid = fixture.Grid;
        grid.SelectedItem = first;
        grid.CurrentColumn = grid.Columns[2];
        grid.Focus();
        Assert.True(grid.BeginEdit());
        fixture.Pump();
        var editor = fixture.Editor();
        Assert.True(editor.Focus());
        editor.SelectAll();
        fixture.Window.KeyTextInput("-");
        fixture.Pump();
        var scroll = fixture.Scroll;
        var edge = new Vector(scroll.Extent.Width - scroll.Viewport.Width, scroll.Extent.Height - scroll.Viewport.Height);
        Scroll("active horizontal out", new Vector(edge.X, 0));
        Assert.True(editor.IsFocused);
        Assert.Same(first, editor.DataContext);
        Scroll("active horizontal return", default);
        fixture.Window.KeyTextInput("7");
        fixture.Pump();
        Assert.Equal(("-7", "-7", 2, 0), (first.QtyText, editor.Text, editor.CaretIndex, first.Qty.CommitCount));
        var phase = combined ? "active combined" : "active vertical";
        Scroll($"{phase} out", new Vector(combined ? edge.X : 0, edge.Y));
        var distant = fixture.Probe.Snapshot();
        Assert.Equal(fixture.Lines[^1].LineId, distant.LastLineId);
        Assert.Equal(combined, distant.VisibleColumns.Contains(39));
        Scroll($"{phase} return", default);
        var returned = fixture.Probe.Snapshot();
        Assert.Equal(first.LineId, returned.SelectedLineId);
        Assert.Equal(("-7", true, 0), (first.QtyText, first.Gift, first.Qty.CommitCount));
        Assert.Contains(2, returned.VisibleColumns);
        output.WriteLine($"{phase}: distant editor={distant.Editor}, returned editor={returned.Editor}");
        if (returned.Editor is null)
        {
            grid.CurrentColumn = grid.Columns[2];
            Assert.True(grid.BeginEdit());
            fixture.Pump();
        }
        Assert.Same(first, fixture.Editor().DataContext);
        Assert.Equal(("-7", 2), (fixture.Editor().Text, fixture.Editor().CaretIndex));

        void Scroll(string phase, Vector offset) =>
            Measure(phase, () => { scroll.Offset = offset; fixture.Pump(); return true; });
    }

    [AvaloniaFact]
    public void IdleGiftChangeInvalidatesAndRebuildsRowlessDisplayValues()
    {
        using var fixture = new Fixture(DataGridVisualLayoutMode.Virtualized);
        var first = fixture.Lines[0];
        var gift = fixture.Grid.Columns[4];
        var accessor = Assert.IsAssignableFrom<IDataGridColumnValueAccessor<SalesLineVm, bool>>(
            DataGridColumnMetadata.GetValueAccessor(gift));
        Assert.True(accessor.CanWrite);
        var renderedValues = new List<bool>();
        // Observe the actual value requests from the drawing pass, forwarding the real
        // fixture accessor. This test runs outside the timing samples.
        DataGridColumnMetadata.SetValueAccessor(gift, new DataGridColumnValueAccessor<SalesLineVm, bool>(row =>
        {
            var value = accessor.GetValue(row);
            if (ReferenceEquals(row, first)) renderedValues.Add(value);
            return value;
        }, accessor.SetValue));
        fixture.Show();
        var before = fixture.Probe.Snapshot();
        Assert.True(before.Rowless && before.ValueCacheMisses > 0);
        Assert.Contains(true, renderedValues);
        renderedValues.Clear();
        fixture.Lines[0].Gift = false;
        fixture.Pump();
        var after = fixture.Probe.Snapshot();
        Assert.Contains(false, renderedValues);
        Assert.DoesNotContain(true, renderedValues);
        Assert.True(after.ValueChanges > before.ValueChanges);
        Assert.True(after.ValueCacheMisses > before.ValueCacheMisses);
        Assert.True(after.Rowless);
        Assert.Equal((1, 0, 0), (after.SurfaceCount, after.OwnedCells, after.VisualCells));
    }

    [AvaloniaTheory]
    [InlineData("vi-VN", "1,25", 2)]
    [InlineData("en-US", "1.25", 3)]
    public void NumericCommitAndCancelRefreshTheDisplayAndReopenRawText(string culture, string raw, int index)
    {
        var line = new SalesLineVm(18, "hộp", culture: CultureInfo.GetCultureInfo(culture));
        using var fixture = new Fixture(DataGridVisualLayoutMode.Virtualized, [line]);
        fixture.Show();
        var grid = fixture.Grid;
        var column = Assert.IsType<DataGridTextColumn>(grid.Columns[index]);
        Assert.Equal(BindingMode.OneWay, Assert.IsType<ReflectionBinding>(column.Binding).Mode);
        var accessor = DataGridColumnMetadata.GetValueAccessor(column);
        Assert.False(accessor.CanWrite);
        var changes = new List<string?>();
        line.PropertyChanged += (_, change) => changes.Add(change.PropertyName);
        grid.SelectedItem = line;
        grid.CurrentColumn = column;
        grid.Focus();
        Open();
        fixture.Editor().SelectAll();
        fixture.Window.KeyTextInput(raw);
        fixture.Pump();
        var beforeCommit = fixture.Probe.Snapshot();
        Assert.Empty(changes);
        Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, true));
        fixture.Pump();
        var property = index == 2 ? nameof(SalesLineVm.QtyText) : nameof(SalesLineVm.UnitPriceText);
        Assert.Equal([property], changes);
        Assert.True(fixture.Probe.Snapshot().ValueChanges > beforeCommit.ValueChanges);
        Assert.Equal(raw, accessor.GetValue(line));
        Open();
        Assert.Equal(raw, fixture.Editor().Text);
        fixture.Editor().SelectAll();
        fixture.Window.KeyTextInput("-");
        fixture.Pump();
        var beforeCancel = fixture.Probe.Snapshot();
        Assert.True(grid.CancelEdit(DataGridEditingUnit.Cell));
        fixture.Pump();
        Assert.Equal([property, property], changes);
        Assert.True(fixture.Probe.Snapshot().ValueChanges > beforeCancel.ValueChanges);
        Assert.Equal(raw, accessor.GetValue(line));
        Open();
        Assert.Equal(raw, fixture.Editor().Text);
        var value = index == 2 ? line.Qty : line.UnitPrice;
        Assert.Equal((1.25m, 1), (value.Value, value.CommitCount));

        void Open()
        {
            Assert.True(grid.BeginEdit());
            fixture.Pump();
            Assert.True(fixture.Editor().Focus());
        }
    }

    [AvaloniaFact]
    public void IneligibleBindingOnAnOtherwiseSupportedColumnUsesRetainedFlatLayout()
    {
        using var fixture = new Fixture(DataGridVisualLayoutMode.Virtualized);
        var quantity = (DataGridBoundColumn)fixture.Grid.Columns[2];
        quantity.Binding = new ReflectionBinding(nameof(SalesLineVm.QtyText))
        {
            Source = fixture.Lines[0], Mode = BindingMode.OneWay
        };
        fixture.Show();
        var observed = fixture.Probe.Snapshot();
        Assert.Equal((GridBackend.Flat, true, 0), (observed.EffectiveBackend, observed.Fallback, observed.SurfaceCount));
        Assert.True(observed.PopulatedCells >= observed.LogicalRows * 40);
        Assert.True(observed.VisualCells >= observed.LogicalRows * 40);
    }

    [AvaloniaFact]
    public void LiveRequestChangeSeparatesRetainedFlatAndSurfaceDrawing()
    {
        using var fixture = new Fixture(DataGridVisualLayoutMode.Virtualized);
        fixture.Show();
        fixture.Grid.VisualLayoutMode = DataGridVisualLayoutMode.Flat;
        fixture.Pump();
        var flat = fixture.Probe.Snapshot();
        Assert.Equal((DataGridVisualLayoutMode.Flat, GridBackend.Flat, false, 0),
            (flat.RequestedMode, flat.EffectiveBackend, flat.Fallback, flat.SurfaceCount));
        Assert.True(flat.PopulatedCells > 0 && flat.VisualCells > 0);
        fixture.Grid.VisualLayoutMode = DataGridVisualLayoutMode.Virtualized;
        fixture.Pump();
        var surface = fixture.Probe.Snapshot();
        Assert.Equal((DataGridVisualLayoutMode.Virtualized, GridBackend.VirtualSurface, false, 1),
            (surface.RequestedMode, surface.EffectiveBackend, surface.Fallback, surface.SurfaceCount));
        Assert.True(surface.RenderPlanCount > 0);
        Assert.Equal(0, surface.VisualCells);
    }

    private T Measure<T>(string phase, Func<T> action)
    {
        long allocation = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var value = action();
        var elapsed = Stopwatch.GetElapsedTime(start);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocation;
        output.WriteLine($"{phase}: {elapsed.TotalMilliseconds:F2} ms, {bytes} UI-thread bytes");
        return value;
    }

    private sealed class Fixture : IDisposable
    {
        public ObservableCollection<SalesLineVm> Lines { get; }
        public DataGrid Grid { get; }
        public Window Window { get; }
        public GridProbe Probe { get; }
        public ScrollViewer Scroll => Grid.GetVisualDescendants().OfType<ScrollViewer>()
            .Single(s => s.Name == "PART_ScrollViewer" && s.TemplatedParent == Grid);

        public Fixture(DataGridVisualLayoutMode mode, ObservableCollection<SalesLineVm>? lines = null)
        {
            Lines = lines ?? new(Enumerable.Range(0, 10_000).Select(i => new SalesLineVm(i % 100 + 1, "hộp", gift: i % 2 == 0)));
            var view = new SalesGridView(Lines, mode);
            Grid = view.Grid;
            Probe = new GridProbe(Grid, Lines);
            Window = new Window { Width = 1280, Height = 800, Content = view };
        }

        public TextBox Editor() => Grid.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsEffectivelyVisible);
        public void Show() { Window.Show(); Pump(); }
        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        public void Dispose() => Window.Close();
    }
}
