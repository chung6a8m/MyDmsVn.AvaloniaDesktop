using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Recovery;

public sealed record PendingOperation(string Origin, string Protocol, Guid DeploymentEpoch, int ActorUserId,
    Guid OperationId, string Fingerprint, string Kind, string Method, string RouteScope, long? TargetId)
{
    internal bool RequiresSalesSnapshot => Protocol == "web5-resolution-v1" && Kind is "Sales.Create" or "Sales.Update";

    internal bool RequiresPairedSalesPost => Protocol == "web5-resolution-v1" && Kind == "Sales.Post";

    internal bool RequiresReceiptDraft => Protocol == "web5-resolution-v1" && Kind is "Receipt.Create" or "Receipt.Update" or "Receipt.Post";

    internal bool RequiresPairedDraft => RequiresPairedSalesPost || RequiresReceiptDraft;

    public bool IsCurrentProtocol => Protocol is "web5-resolution-v1" or "master-write-v1";

    public bool IsRecoverableProtocol => IsCurrentProtocol || Protocol == "web4-v1";

    public static string CanonicalOrigin(Uri origin) =>
        ConnectionProfile.Create("origin", origin.AbsoluteUri).Origin.GetLeftPart(UriPartial.Authority);

    internal static bool IsCanonicalOrigin(string? origin)
    {
        if (origin is null || origin.Length > 300) return false;
        try
        {
            return ConnectionProfile.Create("origin", origin).Origin.GetLeftPart(UriPartial.Authority) == origin;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // Older records are retained with their own protocol even if this runtime cannot resolve them.
    public void ValidateMetadata()
    {
        if (!IsCanonicalOrigin(Origin) || DeploymentEpoch == Guid.Empty || ActorUserId <= 0 || !IsUuidV4(OperationId)
            || Fingerprint is not { Length: 64 } || Fingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            || !BoundedToken(Protocol, 48) || !BoundedToken(Kind, 64)
            || Method is not ("POST" or "PUT" or "PATCH" or "DELETE")
            || RouteScope is not { Length: > 0 and <= 160 } || !RouteScope.StartsWith("/api/", StringComparison.Ordinal)
            || RouteScope.Any(c => !AsciiToken(c) && c is not ('/' or '{' or '}'))
            || TargetId is <= 0)
            throw new ArgumentException("Invalid pending operation identity.");
    }

    public void Validate()
    {
        if (!IsCurrentProtocol) throw new ArgumentException("Unsupported write protocol.");
        ValidateForRecovery();
    }

    public void ValidateForRecovery()
    {
        ValidateMetadata();
        if (Protocol is "web5-resolution-v1" or "web4-v1" && DocumentScope() is { } document
            && (Method, RouteScope, TargetId.HasValue) == document)
            return;
        if (Protocol == "master-write-v1" && TargetId is not > int.MaxValue && MasterScope() is { } master
            && (Method, RouteScope, TargetId.HasValue) == master)
            return;
        throw new ArgumentException("Unsupported write protocol or route.");
    }

    private (string Method, string Route, bool Target)? DocumentScope() => Kind switch
    {
        "Sales.Create" => ("POST", "/api/v1/sales-receipts", false),
        "Sales.Update" => ("PUT", "/api/v1/sales-receipts/{saleId}/draft", true),
        "Sales.Post" => ("POST", "/api/v1/sales-receipts/{saleId}/post", true),
        "Receipt.Create" => ("POST", "/api/v1/goods-receipts", false),
        "Receipt.Update" => ("PUT", "/api/v1/goods-receipts/{receiptId}/draft", true),
        "Receipt.Post" => ("POST", "/api/v1/goods-receipts/{receiptId}/post", true),
        _ => null
    };

    private (string Method, string Route, bool Target)? MasterScope()
    {
        var parts = Kind.Split('.');
        if (parts is ["Catalog", "products" or "warehouses" or "employees" or "customers", var action])
        {
            var route = $"/api/v1/catalog/{parts[1]}";
            return action switch
            {
                "Create" => ("POST", route, false),
                "Update" => ("PUT", route + "/{id}", true),
                "SetActive" => ("PUT", route + "/{id}/active", true),
                _ => null
            };
        }

        return Kind switch
        {
            "Security.User.Create" or "Security.Role.Create" => ("POST", "/api/v1/security/mutations", false),
            "Security.User.Import" or "Security.Role.Import" => ("POST", "/api/v1/security/import/apply", true),
            "Security.User.Update" or "Security.User.SetActive" or "Security.User.SetPassword"
                or "Security.User.SetMembership" or "Security.User.SetPermission"
                or "Security.Role.Update" or "Security.Role.SetActive" or "Security.Role.SetPermission" =>
                ("POST", "/api/v1/security/mutations", true),
            _ => null
        };
    }

    internal static bool IsUuidV4(Guid value) => value.Version == 4 && "89ab".Contains(value.ToString("D")[19]);
    private static bool BoundedToken(string? text, int max) =>
        text is { Length: > 0 } && text.Length <= max && text.All(AsciiToken);
    private static bool AsciiToken(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_';
}
