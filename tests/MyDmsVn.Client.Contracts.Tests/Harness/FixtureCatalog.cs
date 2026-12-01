namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal static class FixtureCatalog
{
    public static byte[] Read(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "backend-contract.lock.json")))
                return File.ReadAllBytes(Path.Combine(directory.FullName, "contracts", "backend", relativePath));
        }
        throw new DirectoryNotFoundException("Cannot locate repository contract corpus.");
    }
}
