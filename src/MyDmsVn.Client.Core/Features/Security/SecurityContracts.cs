using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Security;

public enum SecurityTarget { User, Role }

public sealed record SecurityUser(int UserId, string Username, string DisplayName, string? Email, bool IsActive,
    long AssignmentRevision, IReadOnlyList<int> RoleIds, IReadOnlyList<SecurityDecision> DirectDecisions,
    bool IsProtectedAccount);

public sealed record SecurityRole(int RoleId, string Name, bool IsActive, long AssignmentRevision,
    IReadOnlyList<int> MemberUserIds, IReadOnlyList<string> PermissionKeys);

public sealed record SecurityDecision(string PermissionKey, bool? Decision);
public sealed record SecurityPermission(string Key, string Module, string Description, string Status);
public sealed record SecurityPermissionCatalog(string ApplicationVersion, string CatalogDigest,
    IReadOnlyList<SecurityPermission> Items);

public sealed record SecurityImportEntry(string PermissionKey, bool Granted);
public sealed record SecurityImportPreview(int SchemaVersion, SecurityTarget Target, int TargetId,
    IReadOnlyList<SecurityImportEntry> Entries, string TargetName, long TargetRevision, string CatalogDigest,
    IReadOnlyList<SecurityImportEntry> Additions);

public sealed record SecurityWriteResult(long Revision, bool Changed, long? RelatedRevision, int? AddedCount);

public enum SecurityIssue
{
    InvalidEdit, CapabilityUnavailable, PermissionDenied, BaselineUnavailable, RevisionConflict, PreviewStale
}

public interface ISecurityApi
{
    Task<IReadOnlyList<SecurityUser>> ReadUsersAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<IReadOnlyList<SecurityRole>> ReadRolesAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<SecurityPermissionCatalog> ReadPermissionCatalogAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<bool> CheckPermissionAsync(SessionSnapshot session, string key, CancellationToken cancellationToken);
    Task<OperationCapabilityContext?> ReadOperationContextAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<SecurityImportPreview> PreviewImportAsync(SessionSnapshot session, SecurityTarget target, int targetId,
        string json, CancellationToken cancellationToken);
    WriteIntent PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, SecurityEdit edit);
}
