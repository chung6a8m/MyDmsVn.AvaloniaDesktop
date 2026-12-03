using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Security;

public abstract record SecurityEdit
{
    private protected SecurityEdit(SecurityTarget target, string action)
    {
        Target = target;
        Kind = $"Security.{target}.{action}";
    }

    public string Kind { get; }
    public SecurityTarget Target { get; }
    public int? TargetId => this switch
    {
        SecurityExistingEdit existing => existing.Id,
        SecurityReviewedImport import => import.Preview.TargetId,
        _ => null
    };
    public long? ExpectedRevision => this switch
    {
        SecurityExistingEdit existing => existing.Revision,
        SecurityReviewedImport import => import.Preview.TargetRevision,
        _ => null
    };

    // Records containing a password, personal fields or import JSON must never format their payload.
    public sealed override string ToString() => Kind;
}

public abstract record SecurityExistingEdit : SecurityEdit
{
    private protected SecurityExistingEdit(SecurityTarget target, string action, int id, long revision)
        : base(target, action)
    {
        Id = id;
        Revision = revision;
    }

    public int Id { get; init; }
    public long Revision { get; init; }
}

public sealed record CreateSecurityUser(string Username, string DisplayName, string? Email, bool? IsActive, string Password)
    : SecurityEdit(SecurityTarget.User, "Create");
public sealed record UpdateSecurityUser(int Id, long Revision, string Username, string DisplayName, string? Email)
    : SecurityExistingEdit(SecurityTarget.User, "Update", Id, Revision);
public sealed record SetSecurityUserActive(int Id, long Revision, bool IsActive)
    : SecurityExistingEdit(SecurityTarget.User, "SetActive", Id, Revision);
public sealed record SetSecurityUserPassword(int Id, long Revision, string Password)
    : SecurityExistingEdit(SecurityTarget.User, "SetPassword", Id, Revision);
public sealed record SetSecurityUserMembership(int Id, long Revision, int RoleId, long RoleRevision, bool IsMember)
    : SecurityExistingEdit(SecurityTarget.User, "SetMembership", Id, Revision);
public sealed record SetSecurityUserPermission(int Id, long Revision, string PermissionKey, bool? Decision)
    : SecurityExistingEdit(SecurityTarget.User, "SetPermission", Id, Revision);
public sealed record CreateSecurityRole(string Name, bool? IsActive)
    : SecurityEdit(SecurityTarget.Role, "Create");
public sealed record UpdateSecurityRole(int Id, long Revision, string Name)
    : SecurityExistingEdit(SecurityTarget.Role, "Update", Id, Revision);
public sealed record SetSecurityRoleActive(int Id, long Revision, bool IsActive)
    : SecurityExistingEdit(SecurityTarget.Role, "SetActive", Id, Revision);
public sealed record SetSecurityRolePermission(int Id, long Revision, string PermissionKey, bool IsAssigned)
    : SecurityExistingEdit(SecurityTarget.Role, "SetPermission", Id, Revision);

public sealed record SecurityReviewedImport : SecurityEdit
{
    internal SecurityReviewedImport(SessionSnapshot session, Guid? deploymentEpoch, string json, SecurityImportPreview preview)
        : base(preview.Target, "Import")
    {
        Session = session;
        DeploymentEpoch = deploymentEpoch;
        Json = json;
        Preview = preview with
        {
            Entries = Array.AsReadOnly(preview.Entries.ToArray()),
            Additions = Array.AsReadOnly(preview.Additions.ToArray())
        };
    }

    internal SessionSnapshot Session { get; }
    internal Guid? DeploymentEpoch { get; }
    public string Json { get; }
    public SecurityImportPreview Preview { get; }
}
