using GridLookupDock.Spike.Lookup;
using Xunit;

namespace GridLookupDock.Spike.Tests;

public sealed class LookupSyntheticTests
{
    [Fact]
    public async Task SyntheticLookup_AcceptsCancellationDuringSearch()
    {
        SyntheticProductLookup provider = new();
        using CancellationTokenSource source = new();
        Task<IReadOnlyList<ProductOption>> first = provider.SearchAsync("trà", source.Token);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
    }

    [Theory]
    [InlineData(" cf-01 ", 101, "Cà phê rang", "Gói")]
    [InlineData("NƯỚC", 407, "Nước khoáng", "Chai")]
    [InlineData("túi", 319, "Trà xanh", "Túi")]
    public async Task SyntheticLookup_FiltersCodeNameAndUnit(string filter, int id, string name, string unit)
    {
        IReadOnlyList<ProductOption> matches = await new SyntheticProductLookup().SearchAsync(filter, TestContext.Current.CancellationToken);
        ProductOption product = Assert.Single(matches);
        Assert.Equal((id, name, unit), (product.ProductId, product.Name, product.Unit));
    }
}
