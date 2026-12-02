using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Styling;
using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Views;

internal static class SalesGridRendering
{
    public static void Configure(DataGrid grid, DataGridVisualLayoutMode renderer, GridFixture fixture)
    {
        if (renderer == DataGridVisualLayoutMode.Virtualized)
        {
            if (Application.Current?.TryGetResource("DataGridFlatTheme", null, out var resource) != true
                || resource is not ControlTheme theme)
                throw new InvalidOperationException("The grid requires the pinned DataGridFlatTheme.");
            grid.Theme = theme;
        }
        else if (renderer != DataGridVisualLayoutMode.Nested)
        {
            throw new ArgumentOutOfRangeException(nameof(renderer), renderer, "Choose Nested or Virtualized.");
        }
        grid.VisualLayoutMode = renderer;

        var product = new DataGridColumnValueAccessor<SalesLineVm, int>(row => row.ProductId);
        Add(new DataGridTextColumn(), "Sản phẩm", 120, nameof(SalesLineVm.ProductId), product);
        Add(new DataGridTextColumn(), "Đơn vị", 100, nameof(SalesLineVm.Unit),
            new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.Unit));
        Add(new DataGridTextColumn(), "Số lượng", 130, nameof(SalesLineVm.QtyText),
            new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.QtyText), editable: true);
        Add(new DataGridTextColumn(), "Đơn giá", 150, nameof(SalesLineVm.UnitPriceText),
            new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.UnitPriceText), editable: true);
        Add(new DataGridCheckBoxColumn(), "Quà tặng", 100, nameof(SalesLineVm.Gift),
            new DataGridColumnValueAccessor<SalesLineVm, bool>(row => row.Gift, (row, value) => row.Gift = value),
            editable: true);
        if (fixture == GridFixture.Sales)
        {
            Add(new DataGridTextColumn(), "Mã sản phẩm", 140, nameof(SalesLineVm.ProductCode),
                new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.ProductCode));
            Add(new DataGridTextColumn(), "Tên sản phẩm", 580, nameof(SalesLineVm.ProductName),
                new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.ProductName));
            Add(new DataGridTextColumn(), "ID dòng đã lưu", 180, nameof(SalesLineVm.SaleLineId),
                new DataGridColumnValueAccessor<SalesLineVm, long>(row => row.SaleLineId));
        }
        else
        {
            for (var number = 6; number <= 40; number++)
                Add(new DataGridTextColumn(), $"Cột thử {number}", 120, nameof(SalesLineVm.ProductId), product);
        }

        void Add(DataGridBoundColumn column, string header, int width, string path,
            IDataGridColumnValueAccessor accessor, bool editable = false)
        {
            column.Header = header;
            column.Width = new DataGridLength(width);
            column.IsReadOnly = !editable;
            // An AXAML default anchor disqualifies the drawing surface. Numeric edits are
            // committed by the raw-text controller, so only Gift has a writable binding.
            column.Binding = new ReflectionBinding(path) { Mode = accessor.CanWrite ? BindingMode.TwoWay : BindingMode.OneWay };
            DataGridColumnMetadata.SetValueAccessor(column, accessor);
            grid.Columns.Add(column);
        }
    }
}
