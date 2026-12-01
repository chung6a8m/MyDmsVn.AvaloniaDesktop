using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class VirtualizedEditorHeadlessTests
{
    [Fact]
    public void RuntimeLoadsSourceBackedAssemblyWithAvaloniaFriendIdentity()
    {
        var assembly = typeof(DataGrid).Assembly;
        var name = assembly.GetName();
        Assert.Equal("Avalonia.Controls.DataGrid", name.Name);
        Assert.Equal(new Version(12, 2, 0, 0), name.Version);
        Assert.Equal("c8d484a7012f9a8b", Convert.ToHexStringLower(name.GetPublicKeyToken()!));
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Assert.Equal("12.2.0-mydmsvn.3", version.Split('+')[0]);
    }

    [AvaloniaFact]
    public void HorizontalRoundTripKeepsActiveEditorAttachedAndAcceptsNextKeystroke()
    {
        var lines = new ObservableCollection<SalesLineVm>(Enumerable.Range(0, 10_000)
            .Select(i => new SalesLineVm(i % 100 + 1, "hộp", gift: i % 2 == 0)));
        var first = lines[0];
        var view = new SalesGridView(lines);
        var grid = view.Grid;
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            Pump();
            Assert.Contains(grid.GetVisualDescendants(), v => v.GetType().Name == "DataGridVirtualCellSurface");
            var probe = new GridProbe(grid, lines);
            grid.SelectedItem = first;
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            Assert.True(grid.BeginEdit());
            Pump();
            var editor = VisibleEditor();
            Assert.True(editor.Focus());
            var editing = probe.Snapshot();
            Assert.Equal((40, 40, 40, 1), (editing.CompatibilityCells, editing.OwnedCells, editing.PopulatedCells, editing.VisualCells));
            Assert.Equal(new GridEditor(first.LineId, 2, "TextBox", $"Sales-{first.LineId:N}-2", true, true), editing.Editor);
            Assert.Equal(GridBackend.VirtualSurface, editing.EffectiveBackend);
            Assert.InRange(editing.LogicalRows, 1, 100);
            var owner = editor.FindAncestorOfType<DataGridCell>();
            Assert.NotNull(owner);
            var logicalParent = owner.Parent;
            var visualParent = owner.GetVisualParent();
            int detachments = 0;
            owner.DetachedFromVisualTree += (_, _) => detachments++;
            editor.SelectAll();
            window.KeyTextInput("-");
            Pump();
            Pump();
            Assert.True(editor.IsFocused);
            Assert.Equal(("-", 1, 0), (first.QtyText, first.Qty.Caret, first.Qty.CommitCount));

            var scroll = grid.GetVisualDescendants().OfType<ScrollViewer>()
                .Single(s => s.Name == "PART_ScrollViewer" && s.TemplatedParent == grid);
            scroll.Offset = new Vector(scroll.Extent.Width, scroll.Offset.Y);
            Pump();
            Assert.True(scroll.Offset.X > 0);
            Assert.Equal((true, true), (probe.Snapshot().Editor!.Attached, editor.IsFocused));
            Assert.Equal((1, 1, 1), (editor.SelectionStart, editor.SelectionEnd, editor.CaretIndex));
            scroll.Offset = new Vector(0, scroll.Offset.Y);
            Pump();
            Assert.Equal(0, scroll.Offset.X);
            window.KeyTextInput("7");
            Pump();
            Assert.Equal((true, "-7", "-7", 2, 2, 0, 0),
                (editor.IsFocused, editor.Text, first.QtyText, editor.CaretIndex, first.Qty.Caret,
                 first.Qty.CommitCount, detachments));

            editor.SelectionStart = 0;
            editor.SelectionEnd = 1;
            grid.Columns[0].Width = new DataGridLength(200);
            window.Width = 900;
            Pump();
            Assert.Same(editor, VisibleEditor());
            Assert.Equal((0, 1, "-"), (editor.SelectionStart, editor.SelectionEnd, editor.SelectedText));
            Assert.Same(logicalParent, owner.Parent);
            Assert.Same(visualParent, owner.GetVisualParent());
            Assert.Same(first, editor.DataContext);
            Assert.Equal($"Sales-{first.LineId:N}-2", AutomationProperties.GetAutomationId(editor));
            Assert.True(editor.IsFocused);
            Assert.Equal(0, detachments);

            editor.SelectAll();
            window.KeyTextInput("7");
            Press(Key.Tab);
            var priceEditor = VisibleEditor();
            Assert.NotSame(editor, priceEditor);
            Assert.Same(first, priceEditor.DataContext);
            Assert.True(priceEditor.IsFocused);
            Assert.Equal($"Sales-{first.LineId:N}-3", AutomationProperties.GetAutomationId(priceEditor));
            Assert.Equal(1, first.Qty.CommitCount);
            Assert.Null(owner.GetVisualParent());
            Assert.Single(grid.GetVisualDescendants().OfType<DataGridCell>());
            Press(Key.Escape);
            Assert.False(first.UnitPrice.IsEditing);
            Assert.Equal(0, first.UnitPrice.CommitCount);
            Assert.DoesNotContain(grid.GetVisualDescendants().OfType<TextBox>(), box => box.IsEffectivelyVisible);
            // Escape cancels the cell. Ending the row transaction releases its compatibility cells.
            Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, true));
            Pump();
            Assert.Empty(grid.GetVisualDescendants().OfType<DataGridCell>());
            var ended = probe.Snapshot();
            Assert.Null(ended.Editor);
            Assert.Equal((0, 0, 0), (ended.CompatibilityCells, ended.OwnedCells, ended.VisualCells));
        }
        finally
        {
            window.Close();
        }

        TextBox VisibleEditor() =>
            Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), box => box.IsEffectivelyVisible);

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        void Press(Key key)
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            Pump();
        }
    }

    [AvaloniaFact]
    public void DefaultFixtureDisplaysVisibleColumnsWithoutCreatingCellControls()
    {
        var lines = new ObservableCollection<SalesLineVm> { new(18, "hộp") };
        var view = new SalesGridView(lines);
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.Equal(DataGridVisualLayoutMode.Virtualized, view.Grid.VisualLayoutMode);
            Assert.Empty(view.Grid.GetVisualDescendants().OfType<DataGridCell>());
            var metrics = new GridProbe(view.Grid, lines).Snapshot();
            Assert.Equal(GridBackend.VirtualSurface, metrics.EffectiveBackend);
            Assert.False(metrics.Fallback);
            Assert.True(metrics.Rowless);
            Assert.Equal((1, 1, 0, 0, 0, 0), (metrics.SurfaceCount, metrics.LogicalRows,
                metrics.OwnedRows, metrics.OwnedCells, metrics.PopulatedCells, metrics.VisualCells));
            Assert.Equal(Enumerable.Range(0, 11), metrics.VisibleColumns);
            Assert.Equal(metrics.VisibleColumns.Count, metrics.RenderPlanCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void UnsupportedColumnReportsFlatRetainedCellsOutsideTheRowVisuals()
    {
        var lines = new ObservableCollection<SalesLineVm> { new(18, "hộp") };
        var view = new SalesGridView(lines);
        view.Grid.Columns.Add(new DataGridTemplateColumn { Header = "Unsupported", CellTemplate = new FuncDataTemplate<SalesLineVm>((_, _) => new TextBlock()) });
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            var grid = view.Grid;
            var row = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>());
            Assert.Empty(row.GetVisualDescendants().OfType<DataGridCell>());
            var visualCells = grid.GetVisualDescendants().OfType<DataGridCell>()
                .Count(cell => grid.Columns.Contains(cell.OwningColumn));
            Assert.True(visualCells > 0);
            var metrics = new GridProbe(grid, lines).Snapshot();
            Assert.Equal(visualCells, metrics.VisualCells);
            Assert.Equal((GridBackend.Flat, true, false, 0), (metrics.EffectiveBackend, metrics.Fallback,
                metrics.Rowless, metrics.SurfaceCount));
            Assert.Equal((41, 41, 0), (metrics.OwnedCells, metrics.PopulatedCells, metrics.CompatibilityCells));
            Assert.Contains(4, metrics.VisibleColumns);
        }
        finally
        {
            window.Close();
        }
    }
}
