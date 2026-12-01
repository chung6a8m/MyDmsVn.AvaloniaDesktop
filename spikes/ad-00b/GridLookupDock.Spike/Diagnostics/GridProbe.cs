using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using Pinned = GridLookupDock.Spike.Diagnostics.PinnedGridDiagnostics;

namespace GridLookupDock.Spike.Diagnostics;

public enum GridBackend { Pending, Nested, Flat, VirtualSurface }

public sealed record GridEditor(Guid LineId, int Column, string Type, string? AutomationId, bool Attached, bool Focused);

// Owned rows are the union of displayed rows, attached visuals, both recycle pools,
// the current editing row and the compatibility row. Cells exclude the lazy filler.
// VisualCells counts attached controls, even when clipped or invisible.
public sealed record GridMetrics(int TotalRows, DataGridVisualLayoutMode RequestedMode, GridBackend EffectiveBackend,
    bool Fallback, bool Rowless, int LogicalRows, int FirstSlot, int LastSlot, Guid? FirstLineId, Guid? LastLineId,
    double CellsWidth, Size Viewport, Size Extent, Vector Offset, IReadOnlyList<int> VisibleColumns,
    int SurfaceCount, int RenderPlanCount, int ValueChanges, long ValueCacheMisses,
    int VisualRows, int DisplayedRowControls, int RecycledRows, int OwnedRows, int OwnedCells, int PopulatedCells,
    int CompatibilityCells, int VisualCells, Guid? SelectedLineId, GridEditor? Editor)
{
    public int RealizedRows => VisualRows;
    public int RealizedCells => VisualCells;
}

public sealed class GridProbe(DataGrid grid, IReadOnlyCollection<SalesLineVm> lines)
{
    public GridMetrics Snapshot() => Snapshot(out _);

    internal GridMetrics Snapshot(out Control? editingControl)
    {
        editingControl = null;
        var visuals = grid.GetVisualDescendants().ToArray();
        var presenter = visuals.OfType<DataGridRowsPresenter>().SingleOrDefault(p => ReferenceEquals(p.OwningGrid, grid))
            ?? throw new InvalidOperationException("The DataGridRowsPresenter must be realized before taking a grid snapshot.");
        var display = Pinned.DisplayData(grid);
        var scrolling = Pinned.ScrollingRows(display).Cast<DataGridRow>().ToArray();
        var recycled = Pinned.RecycledRows(display).ToHashSet();
        var visualRows = visuals.OfType<DataGridRow>().ToArray();
        var rows = visualRows.Concat(scrolling).Concat(recycled).ToHashSet();
        var editing = Pinned.EditingRow(grid);
        var compatibility = Pinned.CompatibilityRow(grid);
        if (editing is not null) rows.Add(editing);
        if (compatibility is not null) rows.Add(compatibility);

        var columns = grid.Columns.ToHashSet();
        var editingIndex = Pinned.EditingIndex(grid);
        GridEditor? editor = null;
        int owned = 0, populated = 0, compatibilityCells = 0;
        foreach (var row in rows)
        {
            foreach (var cell in Pinned.OwnedCells(row).Where(c => columns.Contains(c.OwningColumn)))
            {
                owned++;
                if (cell.Content is not null) populated++;
                if (row == compatibility) compatibilityCells++;
                if (row == editing && editingIndex >= 0 && Pinned.CellColumnIndex(cell) == editingIndex
                    && cell.Content is Control control && row.DataContext is SalesLineVm line)
                {
                    editingControl = control;
                    editor = new(line.LineId, cell.OwningColumn.DisplayIndex, control.GetType().Name,
                        AutomationProperties.GetAutomationId(control), TopLevel.GetTopLevel(control) is not null,
                        control.IsKeyboardFocusWithin);
                }
            }
        }
        var visualCells = visuals.OfType<DataGridCell>().Count(cell => columns.Contains(cell.OwningColumn));
        bool rowless = Pinned.Rowless(display);
        var items = rowless
            ? Pinned.VirtualRows(presenter).Cast<object>().Select(Pinned.RowItem).ToArray()
            : scrolling.Select(row => row.DataContext).ToArray();
        var width = Pinned.CellsWidth(grid);
        var surfaceCount = Pinned.SurfaceCount(presenter);
        var backend = grid.VisualLayoutMode switch
        {
            DataGridVisualLayoutMode.Nested => GridBackend.Nested,
            _ when !Pinned.UsesSurface(grid) => GridBackend.Flat,
            _ when surfaceCount == 1 => GridBackend.VirtualSurface,
            _ => GridBackend.Pending
        };
        return new(lines.Count, grid.VisualLayoutMode, backend, Pinned.UsesFallback(grid), rowless,
            Pinned.LogicalRows(display), Pinned.FirstSlot(display), Pinned.LastSlot(display),
            (items.FirstOrDefault() as SalesLineVm)?.LineId, (items.LastOrDefault() as SalesLineVm)?.LineId,
            width, presenter.Viewport, presenter.Extent, presenter.Offset,
            visuals.OfType<DataGridColumnHeader>().Where(h => columns.Contains(h.OwningColumn)
                && IntersectsViewport(h, presenter, width)).Select(h => h.OwningColumn.DisplayIndex).Distinct().Order().ToArray(),
            surfaceCount, Pinned.PlanCount(presenter), Pinned.ValueChanges(presenter), Pinned.CacheMisses(presenter),
            visualRows.Length, scrolling.Length, recycled.Count, rows.Count, owned, populated, compatibilityCells,
            visualCells, (grid.SelectedItem as SalesLineVm)?.LineId, editor);
    }

    // This fixture uses column-only headers. Their horizontal positions share the cells origin,
    // including scroll offsets and partial clipping of the first/last visible columns.
    private static bool IntersectsViewport(DataGridColumnHeader header, DataGridRowsPresenter presenter, double width)
    {
        if (!header.IsEffectivelyVisible || header.TranslatePoint(default, presenter) is not { } origin)
            return false;
        var bounds = new Rect(header.Bounds.Size);
        if (header.Clip is RectangleGeometry clip) bounds = bounds.Intersect(clip.Rect);
        return bounds.Height > 0 && Math.Min(width, origin.X + bounds.Right) > Math.Max(0, origin.X + bounds.X);
    }
}
