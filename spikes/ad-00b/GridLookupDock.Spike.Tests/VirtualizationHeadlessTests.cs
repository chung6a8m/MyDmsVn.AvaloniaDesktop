using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class VirtualizationHeadlessTests(ITestOutputHelper output)
{
    [AvaloniaFact]
    public void ScrollInBothDirections_ReturnsToSameRawLineAndMeasuresRetainedCells()
    {
        long allocation = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var lines = new ObservableCollection<SalesLineVm>(Enumerable.Range(0, 10_000)
            .Select(i => new SalesLineVm(i % 100 + 1, "hộp", gift: i % 2 == 0)));
        var first = lines[0];
        var id = first.LineId;
        var view = new SalesGridView(lines);
        var grid = view.Grid;
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            Pump();
            Sample("fixture, view and first layout");
            Assert.Equal(40, grid.Columns.Count);
            StartSample();
            grid.SelectedItem = first;
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            Assert.True(grid.BeginEdit());
            Pump();
            var editor = grid.GetVisualDescendants().OfType<TextBox>().Single(x => x.IsEffectivelyVisible);
            Assert.True(editor.Focus());
            editor.SelectAll();
            window.KeyTextInput("-");
            Pump();
            Assert.Equal("-", first.QtyText);
            Sample("begin edit and type");
            var probe = new GridProbe(grid, lines);
            var start = probe.Snapshot();
            var scroll = grid.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PART_ScrollViewer" && s.TemplatedParent == grid);
            StartSample();
            scroll.Offset = new Vector(scroll.Extent.Width, scroll.Extent.Height);
            Pump();
            Sample("scroll to last row, column 39");
            var distant = probe.Snapshot();
            Assert.Contains(grid.GetVisualDescendants().OfType<DataGridRow>(), r => r.DataContext == lines[^1] && r.IsEffectivelyVisible);
            Assert.Contains(39, distant.VisibleColumns);
            StartSample();
            scroll.Offset = default;
            Pump();
            Sample("scroll back");
            var returned = probe.Snapshot();
            foreach (var metrics in new[] { start, distant, returned })
            {
                output.WriteLine($"rows={metrics.RealizedRows}/{metrics.TotalRows}, retained cells={metrics.RealizedCells}, visible column indexes=[{string.Join(',', metrics.VisibleColumns)}], active LineId={metrics.ActiveLineId}; fewer retained cells than rows × columns={metrics.RealizedCells < metrics.RealizedRows * grid.Columns.Count}");
                Assert.Equal(10_000, metrics.TotalRows);
                Assert.InRange(metrics.RealizedRows, 1, 9999);
                Assert.InRange(metrics.VisibleColumns.Count, 1, 39);
                Assert.InRange(metrics.RealizedCells, 1, metrics.RealizedRows * grid.Columns.Count);
            }
            Assert.Equal(id, returned.ActiveLineId);
            Assert.Equal((id, "-", true, 0), (first.LineId, first.QtyText, first.Gift, first.Qty.CommitCount));
            Assert.Contains(2, returned.VisibleColumns);
            var editors = grid.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible);
            if (!editors.Any())
            {
                grid.CurrentColumn = grid.Columns[2];
                Assert.True(grid.BeginEdit());
                Pump();
            }
            var restoredEditor = Assert.Single(editors);
            Assert.Same(first, restoredEditor.DataContext);
            Assert.Equal(("-", 1), (restoredEditor.Text, restoredEditor.CaretIndex));
        }
        finally
        {
            window.Close();
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        void Sample(string phase)
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            output.WriteLine($"{phase}: {watch.Elapsed.TotalMilliseconds:F2} ms; UI thread allocations {now - allocation} bytes");
        }

        void StartSample()
        {
            allocation = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
        }
    }
}
