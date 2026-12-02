using CommunityToolkit.Mvvm.ComponentModel;

namespace GridLookupDock.Spike.Lookup;

// The document and view call this controller on the UI context. Await resumes on that same context.
public sealed partial class LookupController(IProductLookup provider) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _active;
    private long _generation;
    private bool _disposed;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))]
    public partial IReadOnlyList<ProductOption> Items { get; private set; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))]
    public partial string? Error { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsLoading { get; private set; }

    internal long Generation => _generation;
    public string? Query { get; private set; }
    public string Status => IsLoading ? "Đang tìm…" : Error ?? (Items.Count == 0 ? "Không có sản phẩm phù hợp." : "");

    public async Task QueryAsync(string query)
    {
        if (_disposed)
            return;

        long generation = ++_generation;
        using CancellationTokenSource request = new();
        _active?.Cancel();
        _active = request;
        Query = query;
        IsLoading = true;
        Error = null;
        Items = [];

        try
        {
            IReadOnlyList<ProductOption> products = await provider.SearchAsync(query, request.Token);
            if (generation == _generation)
                Items = products;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // The replacement query or document close owns the visible state.
        }
        catch (Exception)
        {
            if (generation == _generation)
                Error = "Không thể tải danh sách sản phẩm.";
        }
        finally
        {
            if (generation == _generation)
            {
                _active = null;
                IsLoading = false;
            }
        }
    }

    internal void Reset()
    {
        ++_generation;
        _active?.Cancel();
        _active = null;
        Query = null;
        Items = [];
        IsLoading = false;
        Error = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ++_generation;
        _active?.Cancel();
        _active = null;
        IsLoading = false;
    }
}
