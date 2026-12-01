using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Diagnostics;

public sealed record GridMetrics(int TotalRows, int RealizedRows, int RealizedCells,
    IReadOnlyList<int> VisibleColumns, Guid? ActiveLineId);

public sealed class GridProbe(DataGrid grid, IReadOnlyCollection<SalesLineVm> lines)
{
    public GridMetrics Snapshot()
    {
        var rows = grid.GetVisualDescendants().OfType<DataGridRow>().ToArray();
        var cells = rows.SelectMany(row => row.GetVisualDescendants().OfType<DataGridCell>())
            .Where(cell => grid.Columns.Contains(cell.OwningColumn)).ToArray();
        var viewport = new Rect(grid.Bounds.Size);
        var columns = cells.Where(cell => cell.IsEffectivelyVisible
                && cell.TranslatePoint(default, grid) is { } origin
                && cell.Bounds.Width > 0 && cell.Bounds.Height > 0
                && viewport.Intersects(new Rect(origin, cell.Bounds.Size)))
            .Select(cell => grid.Columns.IndexOf(cell.OwningColumn)).Distinct().Order().ToArray();
        return new(lines.Count, rows.Length, cells.Length, columns, (grid.SelectedItem as SalesLineVm)?.LineId);
    }
}
