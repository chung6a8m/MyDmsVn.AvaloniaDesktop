using System.Collections.Frozen;
using System.Security.Cryptography;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal sealed record OperationIdentity(string Protocol, Guid DeploymentEpoch, int ActorUserId, Guid OperationId,
    string Fingerprint, string Kind, string Method, string RouteScope, long? TargetId)
{
    // Security's public proof is independent of all typed request fields, including credentials.
    public static string NewSecurityProof() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}

internal sealed record OperationScope(string Method, string Route, bool RequiresTarget)
{
    public bool Matches(string method, string route, long? target) =>
        Method == method && Route == route && (RequiresTarget ? target is > 0 : target is null);
}

internal static class OperationScopes
{
    public static readonly FrozenDictionary<string, OperationScope> Documents =
        new Dictionary<string, OperationScope>(StringComparer.Ordinal)
        {
            ["Sales.Create"] = new("POST", "/api/v1/sales-receipts", false),
            ["Sales.Update"] = new("PUT", "/api/v1/sales-receipts/{saleId}/draft", true),
            ["Sales.Post"] = new("POST", "/api/v1/sales-receipts/{saleId}/post", true),
            ["Receipt.Create"] = new("POST", "/api/v1/goods-receipts", false),
            ["Receipt.Update"] = new("PUT", "/api/v1/goods-receipts/{receiptId}/draft", true),
            ["Receipt.Post"] = new("POST", "/api/v1/goods-receipts/{receiptId}/post", true)
        }.ToFrozenDictionary(StringComparer.Ordinal);

    public static readonly FrozenDictionary<string, OperationScope> Master = MasterScopes();

    private static FrozenDictionary<string, OperationScope> MasterScopes()
    {
        var scopes = new Dictionary<string, OperationScope>(StringComparer.Ordinal);
        foreach (var family in new[] { "products", "warehouses", "employees", "customers" })
        {
            var route = $"/api/v1/catalog/{family}";
            scopes.Add($"Catalog.{family}.Create", new("POST", route, false));
            scopes.Add($"Catalog.{family}.Update", new("PUT", route + "/{id}", true));
            scopes.Add($"Catalog.{family}.SetActive", new("PUT", route + "/{id}/active", true));
        }

        foreach (var kind in new[] {
            "Security.User.Create", "Security.User.Update", "Security.User.SetActive", "Security.User.SetPassword",
            "Security.User.SetMembership", "Security.User.SetPermission", "Security.User.Import",
            "Security.Role.Create", "Security.Role.Update", "Security.Role.SetActive", "Security.Role.SetPermission", "Security.Role.Import" })
        {
            var route = kind.EndsWith(".Import", StringComparison.Ordinal) ? "/api/v1/security/import/apply" : "/api/v1/security/mutations";
            scopes.Add(kind, new("POST", route, !kind.EndsWith(".Create", StringComparison.Ordinal)));
        }
        return scopes.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
