using System.Collections;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace GridLookupDock.Spike.Diagnostics;

// Read-only adapter for the source revision recorded in ProDataGrid.Patched/upstream.json.
// Resolve names and signatures once. A changed dependency must not produce plausible zero counts.
internal static class PinnedGridDiagnostics
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Type Grid = typeof(DataGrid);
    private static readonly Type Presenter = typeof(DataGridRowsPresenter);
    private static readonly Type Display = InternalType("Avalonia.Controls.DataGridDisplayData");
    private static readonly Type Cells = InternalType("Avalonia.Controls.DataGridCellCollection");
    private static readonly Type VirtualRow = InternalType("Avalonia.Controls.Primitives.DataGridVirtualRowInfo");

    internal static readonly Func<object, object> DisplayData = Property<object>(Grid, "DisplayData");
    internal static readonly Func<object, bool> UsesSurface = Property<bool>(Grid, "UsesVirtualCellSurface");
    internal static readonly Func<object, bool> UsesFallback = Property<bool>(Grid, "UsesVirtualCellSurfaceFallback");
    internal static readonly Func<object, double> CellsWidth = Property<double>(Grid, "CellsWidth");
    internal static readonly Func<object, DataGridRow?> EditingRow = Property<DataGridRow?>(Grid, "EditingRow");
    internal static readonly Func<object, int> EditingIndex = Property<int>(Grid, "EditingColumnIndex");
    internal static readonly Func<object, DataGridRow?> CompatibilityRow = Field<DataGridRow?>(Grid, "_virtualCompatibilityRow");

    internal static readonly Func<object, int> LogicalRows = Property<int>(Display, "NumDisplayedScrollingElements");
    internal static readonly Func<object, bool> Rowless = Property<bool>(Display, "HasVirtualScrollingElements");
    internal static readonly Func<object, int> FirstSlot = Property<int>(Display, "FirstScrollingSlot");
    internal static readonly Func<object, int> LastSlot = Property<int>(Display, "LastScrollingSlot");
    internal static readonly Func<object, IEnumerable<Control>> ScrollingRows = Method<IEnumerable<Control>>(Display, "GetScrollingRows");
    private static readonly Func<object, Stack<DataGridRow>> Recycled = Field<Stack<DataGridRow>>(Display, "_recycledRows");
    private static readonly Func<object, Dictionary<object, Stack<DataGridRow>>> KeyedRecycled =
        Field<Dictionary<object, Stack<DataGridRow>>>(Display, "_keyedRecycledRows");

    internal static readonly Func<object, int> SurfaceCount = Property<int>(Presenter, "VirtualSurfaceCount");
    internal static readonly Func<object, int> PlanCount = Property<int>(Presenter, "VirtualColumnRenderPlanCount");
    internal static readonly Func<object, int> ValueChanges = Property<int>(Presenter, "VirtualValueChangeCount");
    internal static readonly Func<object, long> CacheMisses = Property<long>(Presenter, "VirtualCellValueCacheMissCount");
    internal static readonly Func<object, IEnumerable> VirtualRows = Property<IEnumerable>(Presenter, "LightweightVirtualRows");
    internal static readonly Func<object, object> RowItem = Property<object>(VirtualRow, "Item");

    private static readonly Func<object, object> RowCells = Property<object>(typeof(DataGridRow), "Cells");
    private static readonly Func<object, IEnumerator> CellEnumerator = Method<IEnumerator>(Cells, "GetEnumerator");
    internal static readonly Func<object, int> CellColumnIndex = Property<int>(typeof(DataGridCell), "ColumnIndex");

    internal static IEnumerable<DataGridRow> RecycledRows(object display) =>
        Recycled(display).Concat(KeyedRecycled(display).Values.SelectMany(pool => pool));

    internal static IEnumerable<DataGridCell> OwnedCells(DataGridRow row)
    {
        var iterator = CellEnumerator(RowCells(row));
        try
        {
            while (iterator.MoveNext()) yield return (DataGridCell)iterator.Current;
        }
        finally
        {
            (iterator as IDisposable)?.Dispose();
        }
    }

    private static Type InternalType(string name) => Grid.Assembly.GetType(name, throwOnError: true)!;

    private static Func<object, T> Property<T>(Type type, string name)
    {
        var property = type.GetProperty(name, Members);
        if (property?.GetMethod is null || !typeof(T).IsAssignableFrom(property.PropertyType))
            throw new MissingMemberException(type.FullName, name);
        return owner => (T)property.GetValue(owner)!;
    }

    private static Func<object, T> Field<T>(Type type, string name)
    {
        var field = type.GetField(name, Members);
        if (field is null || !typeof(T).IsAssignableFrom(field.FieldType))
            throw new MissingFieldException(type.FullName, name);
        return owner => (T)field.GetValue(owner)!;
    }

    private static Func<object, T> Method<T>(Type type, string name)
    {
        var method = type.GetMethod(name, Members, Type.EmptyTypes);
        if (method is null || !typeof(T).IsAssignableFrom(method.ReturnType))
            throw new MissingMethodException(type.FullName, name);
        return owner => (T)method.Invoke(owner, null)!;
    }
}
