namespace MyDmsVn.Client.Core.Capabilities;

public enum WriteCapabilityProfile { ReadOnly, DocumentWeb5, MasterWriteV1 }

public enum WriteCapabilityAssessment
{
    ReadOnly,
    UnverifiedContext,
    UnsupportedProtocol,
    UnsupportedKind,
    MissingPermission,
    MissingCatalogConcurrency,
    Supported
}

public sealed record OperationCapabilityContext(string Protocol, Guid DeploymentEpoch, int ActorUserId,
    IReadOnlySet<string>? SupportedKinds, string? CatalogConcurrency);

public interface IWriteCapabilityProbe
{
    Task<WriteCapabilityAssessment> AssessAsync(WriteCapabilityProfile profile, string kind,
        CancellationToken cancellationToken, Guid? expectedEpoch = null);
}

// Capability discovery only. Dispatch also needs AD-02B admission and current permission.
public static class WriteCapabilityPolicy
{
    private static readonly string[] CatalogKinds = ["products", "warehouses", "employees", "customers"];
    private static readonly string[] CatalogActions = ["Create", "Update", "SetActive"];
    private static readonly string[] SecurityKinds =
    [
        "Security.User.Create", "Security.User.Update", "Security.User.SetActive",
        "Security.User.SetPassword", "Security.User.SetMembership", "Security.User.SetPermission",
        "Security.Role.Create", "Security.Role.Update", "Security.Role.SetActive", "Security.Role.SetPermission",
        "Security.User.Import", "Security.Role.Import"
    ];

    public static WriteCapabilityAssessment Evaluate(WriteCapabilityProfile profile, string kind, int sessionActor,
        OperationCapabilityContext? context, IReadOnlyDictionary<string, SessionCapabilities> features,
        bool masterFeatureWriteGranted = false, Guid? expectedEpoch = null, bool requireCatalogConcurrency = false)
    {
        if (profile == WriteCapabilityProfile.ReadOnly)
            return WriteCapabilityAssessment.ReadOnly;
        if (context is null || sessionActor <= 0 || context.ActorUserId != sessionActor ||
            context.DeploymentEpoch == Guid.Empty || (expectedEpoch.HasValue && context.DeploymentEpoch != expectedEpoch.Value))
            return WriteCapabilityAssessment.UnverifiedContext;

        return profile switch
        {
            WriteCapabilityProfile.DocumentWeb5 when context.Protocol == "web5-resolution-v1" =>
                Document(kind, features),
            WriteCapabilityProfile.MasterWriteV1 when context.Protocol == "master-write-v1" =>
                Master(kind, context, masterFeatureWriteGranted, requireCatalogConcurrency),
            _ => WriteCapabilityAssessment.UnsupportedProtocol
        };
    }

    private static WriteCapabilityAssessment Document(string kind, IReadOnlyDictionary<string, SessionCapabilities> features)
    {
        var feature = kind switch
        {
            "Sales.Create" or "Sales.Update" or "Sales.Post" => "sales",
            "Receipt.Create" or "Receipt.Update" or "Receipt.Post" => "goods-receipts",
            _ => null
        };
        if (feature is null)
            return WriteCapabilityAssessment.UnsupportedKind;
        if (!features.TryGetValue(feature, out var capabilities))
            return WriteCapabilityAssessment.MissingPermission;

        var granted = kind.EndsWith(".Post", StringComparison.Ordinal) ? capabilities.CanPost : capabilities.CanWrite;
        return granted ? WriteCapabilityAssessment.Supported : WriteCapabilityAssessment.MissingPermission;
    }

    private static WriteCapabilityAssessment Master(string kind, OperationCapabilityContext context,
        bool masterFeatureWriteGranted, bool requireCatalogConcurrency)
    {
        var parts = kind.Split('.');
        var isCatalog = parts.Length == 3 && parts[0] == "Catalog" &&
            CatalogKinds.Contains(parts[1], StringComparer.Ordinal) &&
            CatalogActions.Contains(parts[2], StringComparer.Ordinal);
        if ((!isCatalog && !SecurityKinds.Contains(kind, StringComparer.Ordinal)) ||
            context.SupportedKinds?.Contains(kind, StringComparer.Ordinal) != true)
            return WriteCapabilityAssessment.UnsupportedKind;

        if (isCatalog && (requireCatalogConcurrency || parts[2] != "Create") && context.CatalogConcurrency != "catalog-rowversion-v1")
            return WriteCapabilityAssessment.MissingCatalogConcurrency;

        return masterFeatureWriteGranted ? WriteCapabilityAssessment.Supported : WriteCapabilityAssessment.MissingPermission;
    }
}
