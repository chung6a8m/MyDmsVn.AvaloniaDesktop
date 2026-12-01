namespace MyDmsVn.Client.Contracts.Tests.Harness;

// Normalized feature capability plus context from the same authenticated session and origin.
internal sealed record CapabilitySnapshot(string Protocol, Guid DeploymentEpoch, int ActorUserId, bool CanWrite,
    bool CanPost, IReadOnlySet<string>? SupportedKinds, string? CatalogConcurrency, Guid SessionEpoch, int SessionActor);
internal enum LocalProfile { ReadOnly, DocumentWeb5, MasterWriteV1 }
internal sealed record WriteAdmission(bool Allowed, string Reason);

internal static class CapabilityPolicy
{
    public static WriteAdmission Evaluate(CapabilitySnapshot snapshot, LocalProfile profile, string kind)
    {
        if (profile == LocalProfile.ReadOnly)
            return new(false, "read-only");
        if (snapshot.ActorUserId <= 0 || snapshot.ActorUserId != snapshot.SessionActor ||
            snapshot.DeploymentEpoch == Guid.Empty || snapshot.DeploymentEpoch != snapshot.SessionEpoch)
            return new(false, "context");

        switch (profile)
        {
            case LocalProfile.DocumentWeb5 when snapshot.Protocol == "web5-resolution-v1":
                if (!OperationScopes.Documents.ContainsKey(kind))
                    return new(false, "kind");
                if (kind.EndsWith(".Post", StringComparison.Ordinal))
                    return snapshot.CanPost ? new(true, "admitted") : new(false, "post");
                break;
            case LocalProfile.MasterWriteV1 when snapshot.Protocol == "master-write-v1":
                if (!OperationScopes.Master.TryGetValue(kind, out var scope) ||
                    snapshot.SupportedKinds?.Contains(kind, StringComparer.Ordinal) != true)
                    return new(false, "kind");
                if (kind.StartsWith("Catalog.", StringComparison.Ordinal) && scope.RequiresTarget &&
                    snapshot.CatalogConcurrency != "catalog-rowversion-v1")
                    return new(false, "concurrency");
                break;
            default:
                return new(false, "protocol");
        }
        return snapshot.CanWrite ? new(true, "admitted") : new(false, "write");
    }
}
