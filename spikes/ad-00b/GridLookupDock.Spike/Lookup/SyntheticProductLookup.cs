namespace GridLookupDock.Spike.Lookup;

public sealed class SyntheticProductLookup : IProductLookup
{
    private static readonly ProductOption[] Catalog =
    [
        new(101, "CF-01", "Cà phê rang", "Gói"),
        new(208, "TR-02", "Trà sen", "Hộp"),
        new(319, "TR-03", "Trà xanh", "Túi"),
        new(407, "NU-04", "Nước khoáng", "Chai"),
        new(512, "GA-05", "Gạo thơm", "Kg"),
        new(601, "SU-06", "Sữa tươi", "Hộp")
    ];

    public async Task<IReadOnlyList<ProductOption>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(180), cancellationToken);
        string filter = query.Trim();
        return Catalog.Where(product =>
            product.Code.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            product.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            product.Unit.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
