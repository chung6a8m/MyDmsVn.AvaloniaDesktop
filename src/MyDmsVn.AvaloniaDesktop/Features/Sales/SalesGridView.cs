using System.Collections.ObjectModel;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed class SalesGridView(ObservableCollection<SalesLineViewModel> lines, IProductReader products)
    : DocumentGridView(lines, lines, products, SalesGridRendering.Configure, "Sales", "Dòng bán hàng")
{
    public new SalesLineViewModel? SelectedLine => base.SelectedLine as SalesLineViewModel;
}
