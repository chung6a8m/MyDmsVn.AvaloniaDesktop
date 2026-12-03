using Avalonia.Controls;
using Avalonia.Data;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

internal static class DocumentGridColumns
{
    public static void EnableNestedEditing(DataGrid grid)
    {
        grid.VisualLayoutMode = DataGridVisualLayoutMode.Nested;
        grid.EditTriggers |= DataGridEditTriggers.TextInput | DataGridEditTriggers.CellDoubleClick;
    }

    public static void Add<TRow, T>(DataGrid grid, DataGridBoundColumn column, string header, int width,
        string path, Func<TRow, T> get, bool editable = false, Action<TRow, T>? set = null)
    {
        var accessor = new DataGridColumnValueAccessor<TRow, T>(get, set);
        column.Header = header;
        column.Width = new DataGridLength(width);
        column.IsReadOnly = !editable;
        // Product and numeric edits commit through their controllers after grid validation.
        column.Binding = new ReflectionBinding(path) { Mode = accessor.CanWrite ? BindingMode.TwoWay : BindingMode.OneWay };
        DataGridColumnMetadata.SetValueAccessor(column, accessor);
        grid.Columns.Add(column);
    }
}
