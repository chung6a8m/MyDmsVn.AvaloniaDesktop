namespace GridLookupDock.Spike.Lookup;

public sealed record ProductOption(int ProductId, string Code, string Name, string Unit);

public interface IProductLookup
{
    Task<IReadOnlyList<ProductOption>> SearchAsync(string query, CancellationToken cancellationToken);
}
