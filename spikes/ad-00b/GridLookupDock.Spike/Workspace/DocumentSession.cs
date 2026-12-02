using System.Collections.ObjectModel;
using System.Globalization;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;

namespace GridLookupDock.Spike.Workspace;

public sealed class DocumentSession(Guid documentId, IProductLookup? provider = null, CultureInfo? editorCulture = null) : IDisposable
{
    public Guid DocumentId { get; } = documentId;
    public ObservableCollection<SalesLineVm> Lines { get; } = [];
    public LookupController Lookup { get; } = new(provider ?? new SyntheticProductLookup());
    public bool IsDisposed { get; private set; }

    public SalesLineVm AddLine(int productId, string unit, decimal qty = 1m, decimal unitPrice = 0m, bool gift = false,
        string productCode = "", string productName = "", long saleLineId = 0)
    {
        var line = new SalesLineVm(productId, unit, qty, unitPrice, gift, editorCulture)
        {
            ProductCode = productCode, ProductName = productName, SaleLineId = saleLineId
        };
        Lines.Add(line);
        return line;
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        Lookup.Dispose();
    }
}
