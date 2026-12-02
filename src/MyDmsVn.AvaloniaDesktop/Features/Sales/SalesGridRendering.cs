using Avalonia.Controls;
using Avalonia.Data;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal static class SalesGridRendering
{
    public static void Configure(DataGrid grid)
    {
        grid.VisualLayoutMode = DataGridVisualLayoutMode.Nested;
        grid.EditTriggers |= DataGridEditTriggers.TextInput | DataGridEditTriggers.CellDoubleClick;
        Add(new ProductLookupColumn(), "Sản phẩm", 120, nameof(SalesLineViewModel.ProductText),
            new DataGridColumnValueAccessor<SalesLineViewModel, string>(row => row.ProductText), editable: true);
        Add(new DataGridTextColumn(), "Đơn vị", 100, nameof(SalesLineViewModel.Unit),
            new DataGridColumnValueAccessor<SalesLineViewModel, string>(row => row.Unit));
        Add(new DataGridTextColumn(), "Số lượng", 130, nameof(SalesLineViewModel.QtyText),
            new DataGridColumnValueAccessor<SalesLineViewModel, string>(row => row.QtyText), editable: true);
        Add(new DataGridTextColumn(), "Đơn giá", 150, nameof(SalesLineViewModel.UnitPriceText),
            new DataGridColumnValueAccessor<SalesLineViewModel, string>(row => row.UnitPriceText), editable: true);
        Add(new DataGridCheckBoxColumn(), "Quà tặng", 100, nameof(SalesLineViewModel.Gift),
            new DataGridColumnValueAccessor<SalesLineViewModel, bool>(row => row.Gift, (row, value) => row.Gift = value),
            editable: true);
        Add(new DataGridTextColumn(), "Tên sản phẩm", 250, nameof(SalesLineViewModel.ProductName),
            new DataGridColumnValueAccessor<SalesLineViewModel, string>(row => row.ProductName));

        void Add(DataGridBoundColumn column, string header, int width, string path,
            IDataGridColumnValueAccessor accessor, bool editable = false)
        {
            column.Header = header;
            column.Width = new DataGridLength(width);
            column.IsReadOnly = !editable;
            // Product and numeric edits commit through their controllers after grid validation.
            column.Binding = new ReflectionBinding(path) { Mode = accessor.CanWrite ? BindingMode.TwoWay : BindingMode.OneWay };
            DataGridColumnMetadata.SetValueAccessor(column, accessor);
            grid.Columns.Add(column);
        }
    }
}
