using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.Security;

public static class SecurityOperations
{
    public static IReadOnlyList<string> Kinds { get; } = Array.AsReadOnly(new[]
    {
        "Security.User.Create", "Security.User.Update", "Security.User.SetActive",
        "Security.User.SetPassword", "Security.User.SetMembership", "Security.User.SetPermission",
        "Security.Role.Create", "Security.Role.Update", "Security.Role.SetActive", "Security.Role.SetPermission",
        "Security.User.Import", "Security.Role.Import"
    });

    public static SecurityTarget TargetFor(string kind)
    {
        if (!Kinds.Contains(kind, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(kind));
        return kind.StartsWith("Security.User.", StringComparison.Ordinal) ? SecurityTarget.User : SecurityTarget.Role;
    }

    public static string ManagePermission(SecurityTarget target) => target switch
    {
        SecurityTarget.User => "Security.Users.Manage",
        SecurityTarget.Role => "Security.Roles.Manage",
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    };

    internal static (string Method, string Route, bool Target)? Scope(string kind)
    {
        if (!Kinds.Contains(kind, StringComparer.Ordinal))
            return null;
        return ("POST", kind.EndsWith(".Import", StringComparison.Ordinal)
            ? "/api/v1/security/import/apply" : "/api/v1/security/mutations",
            !kind.EndsWith(".Create", StringComparison.Ordinal));
    }

    public static bool IsVersionedMutation(string kind) => Scope(kind)?.Target == true;

    internal static bool Includes(PendingOperation pending) => pending.Protocol == "master-write-v1"
        && Kinds.Contains(pending.Kind, StringComparer.Ordinal);

    internal static bool MatchesResult(string kind, SecurityWriteResult result) =>
        result.Revision >= 0 && result.RelatedRevision is not < 0 && result.AddedCount is not < 0
        && kind.EndsWith(".Import", StringComparison.Ordinal) == result.AddedCount.HasValue
        && (kind == "Security.User.SetMembership") == result.RelatedRevision.HasValue;
}
