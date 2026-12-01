using System.Collections.ObjectModel;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;

namespace GridLookupDock.Spike.Workspace;

public sealed class DocumentSession(Guid documentId, IProductLookup? provider = null) : IDisposable
{
    public Guid DocumentId { get; } = documentId;
    public ObservableCollection<SalesLineVm> Lines { get; } = [];
    public LookupController Lookup { get; } = new(provider ?? new SyntheticProductLookup());
    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        Lookup.Dispose();
    }
}
