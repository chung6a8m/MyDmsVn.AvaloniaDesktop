using Avalonia.Controls;
using MyDmsVn.AvaloniaDesktop.Features.Shared;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal static class SalesGridRendering
{
    public static void Configure(DataGrid grid)
    {
        DocumentGridColumns.EnableNestedEditing(grid);
        DocumentGridColumns.Add(grid, new ProductLookupColumn(), "Sản phẩm", 120, nameof(SalesLineViewModel.ProductText),
            (SalesLineViewModel row) => row.ProductText, editable: true);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Đơn vị", 100, nameof(SalesLineViewModel.Unit),
            (SalesLineViewModel row) => row.Unit);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Số lượng", 130, nameof(SalesLineViewModel.QtyText),
            (SalesLineViewModel row) => row.QtyText, editable: true);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Đơn giá", 150, nameof(SalesLineViewModel.UnitPriceText),
            (SalesLineViewModel row) => row.UnitPriceText, editable: true);
        DocumentGridColumns.Add(grid, new DataGridCheckBoxColumn(), "Quà tặng", 100, nameof(SalesLineViewModel.Gift),
            (SalesLineViewModel row) => row.Gift, editable: true, set: (row, value) => row.Gift = value);
        DocumentGridColumns.Add(grid, new DataGridTextColumn(), "Tên sản phẩm", 250, nameof(SalesLineViewModel.ProductName),
            (SalesLineViewModel row) => row.ProductName);
    }
}
