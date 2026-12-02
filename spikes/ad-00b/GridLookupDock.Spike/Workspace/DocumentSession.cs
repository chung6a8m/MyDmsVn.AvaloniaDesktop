using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;

namespace GridLookupDock.Spike.Workspace;

public sealed class DocumentSession : IDisposable
{
    private readonly CultureInfo? _culture;
    private readonly IProductLookup _provider;
    private ProductEditSession? _edit;
    public Guid DocumentId { get; }
    public ObservableCollection<SalesLineVm> Lines { get; }
    public LookupController Lookup { get; }

    public DocumentSession(Guid documentId, IProductLookup? provider = null, CultureInfo? editorCulture = null)
        : this(documentId, [], provider, editorCulture) { }

    internal DocumentSession(Guid documentId, ObservableCollection<SalesLineVm> lines,
        IProductLookup? provider, CultureInfo? editorCulture)
    {
        DocumentId = documentId;
        Lines = lines;
        _provider = provider ?? new SyntheticProductLookup();
        _culture = editorCulture;
        Lookup = new(_provider);
    }
    public bool IsDisposed { get; private set; }

    public SalesLineVm AddLine(int productId, string unit, decimal qty = 1m, decimal unitPrice = 0m, bool gift = false,
        string productCode = "", string productName = "", long saleLineId = 0)
    {
        var line = new SalesLineVm(productId, unit, qty, unitPrice, gift, _culture)
        {
            ProductCode = productCode, ProductName = productName, SaleLineId = saleLineId
        };
        Lines.Add(line);
        return line;
    }

    internal ProductEditSession? BeginProductEdit(SalesLineVm row)
    {
        if (IsDisposed || !Lines.Contains(row)) return null;
        EndProductEdit(_edit);
        Lines.CollectionChanged += OnLinesChanged;
        return _edit = new ProductEditSession(row, _provider);
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_edit is { } edit && !Lines.Contains(edit.Row)) EndProductEdit(edit);
    }

    internal void EndProductEdit(ProductEditSession? edit, bool commit = false)
    {
        if (edit is null || !ReferenceEquals(_edit, edit)) return;
        _edit = null;
        Lines.CollectionChanged -= OnLinesChanged;
        var candidate = edit.Candidate;
        edit.End();
        if (commit && !IsDisposed && Lines.Contains(edit.Row) && candidate is not null)
            edit.Row.ApplyProduct(candidate);
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        EndProductEdit(_edit);
        Lookup.Dispose();
    }
}
