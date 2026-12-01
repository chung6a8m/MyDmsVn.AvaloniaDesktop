using GridLookupDock.Spike.Lookup;
using Xunit;

namespace GridLookupDock.Spike.Tests;

public sealed class LookupRaceTests
{
    private static readonly ProductOption First = new(101, "SP-A", "Cà phê", "Gói");
    private static readonly ProductOption Second = new(202, "SP-B", "Trà", "Hộp");

    [Fact]
    public async Task LateResponse_DoesNotReplaceNewerResults()
    {
        DeferredProducts provider = new();
        using LookupController lookup = new(provider);
        Task first = lookup.QueryAsync("A");
        Task second = lookup.QueryAsync("B");
        provider.Complete("B", Second);
        await second;
        provider.Complete("A", First);
        await first;

        Assert.Equal(Second, Assert.Single(lookup.Items));
        Assert.Null(lookup.Error);
        Assert.False(lookup.IsLoading);
    }

    [Fact]
    public async Task DisposedLookup_IgnoresCompletion()
    {
        DeferredProducts provider = new();
        LookupController lookup = new(provider);
        Task pending = lookup.QueryAsync("A");
        lookup.Dispose();
        int notifications = 0;
        lookup.PropertyChanged += (_, _) => notifications++;
        provider.Complete("A", First);
        await pending;

        Assert.True(provider.Tokens["A"].IsCancellationRequested);
        Assert.Empty(lookup.Items);
        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task CancelledQuery_DoesNotShowErrorForCurrentQuery()
    {
        DeferredProducts provider = new();
        using LookupController lookup = new(provider);
        Task first = lookup.QueryAsync("A");
        Task second = lookup.QueryAsync("B");
        provider.Cancel("A");
        await first;

        Assert.True(provider.Tokens["A"].IsCancellationRequested);
        Assert.True(lookup.IsLoading);
        Assert.Null(lookup.Error);
        provider.Complete("B", Second);
        await second;
        Assert.Equal(Second, Assert.Single(lookup.Items));
    }

    [Fact]
    public async Task FailedQuery_ClearsOldResultsAndAllowsRetry()
    {
        DeferredProducts provider = new();
        using LookupController lookup = new(provider);
        Task first = lookup.QueryAsync("A");
        provider.Complete("A", First);
        await first;
        Task second = lookup.QueryAsync("B");
        Assert.Empty(lookup.Items);
        provider.Fail("B");
        await second;
        Assert.NotNull(lookup.Error);
        Assert.False(lookup.IsLoading);

        Task retry = lookup.QueryAsync("retry");
        provider.Complete("retry", Second);
        await retry;
        Assert.Null(lookup.Error);
        Assert.Equal(Second, Assert.Single(lookup.Items));
    }
}

internal sealed class DeferredProducts : IProductLookup
{
    private readonly Dictionary<string, TaskCompletionSource<IReadOnlyList<ProductOption>>> _pending = [];
    public Dictionary<string, CancellationToken> Tokens { get; } = [];

    public Task<IReadOnlyList<ProductOption>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        Tokens.Add(query, cancellationToken);
        TaskCompletionSource<IReadOnlyList<ProductOption>> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending.Add(query, source);
        return source.Task;
    }

    public void Complete(string query, params ProductOption[] products) => _pending[query].SetResult(products);
    public void Cancel(string query) => _pending[query].SetCanceled();
    public void Fail(string query) => _pending[query].SetException(new InvalidOperationException("lookup unavailable"));
}
