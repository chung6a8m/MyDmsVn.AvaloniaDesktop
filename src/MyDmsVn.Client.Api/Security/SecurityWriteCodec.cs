using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Security;

internal static class SecurityWriteCodec
{
    private const string Mutations = "/api/v1/security/mutations";
    private const string ImportApply = "/api/v1/security/import/apply";
    private const int MaximumImportUtf8Bytes = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static WriteIntent Prepare(SessionSnapshot session, Guid epoch, SecurityEdit edit)
    {
        byte[] body = Encode(edit);
        try
        {
            // WriteIntent assigns an independent random proof for Security. The server binds the
            // exact request values to an internal keyed digest, including any password or import text.
            return new WriteIntent(PendingOperation.CanonicalOrigin(session.Profile.Origin), "master-write-v1",
                epoch, session.Identity.UserId, "", edit.Kind, "POST",
                edit is SecurityReviewedImport ? ImportApply : Mutations, edit.TargetId, body,
                edit.ExpectedRevision?.ToString(CultureInfo.InvariantCulture),
                (edit as SetSecurityUserMembership)?.RoleId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    internal static byte[] Encode(SecurityEdit edit)
    {
        int target = (int)edit.Target;
        int? targetId = edit.TargetId;
        long? expectedRevision = edit.ExpectedRevision;
        if (targetId is <= 0 || expectedRevision is < 0 || targetId.HasValue != expectedRevision.HasValue)
            throw new ArgumentException("Invalid Security target or revision.", nameof(edit));

        object body = edit switch
        {
            CreateSecurityUser user => new
            {
                target, operation = 0, name = user.Username, displayName = user.DisplayName,
                email = user.Email, isActive = user.IsActive, password = user.Password
            },
            UpdateSecurityUser user => new
            {
                target, operation = 1, targetId, name = user.Username, displayName = user.DisplayName,
                email = user.Email, expectedRevision
            },
            SetSecurityUserActive user => new { target, operation = 2, targetId, isActive = user.IsActive, expectedRevision },
            SetSecurityUserPassword user => new { target, operation = 3, targetId, password = user.Password, expectedRevision },
            SetSecurityUserMembership member when member.RoleId > 0 && member.RoleRevision >= 0 => new
            {
                target, operation = 4, targetId, relatedId = member.RoleId, isActive = member.IsMember,
                expectedRevision, expectedRelatedRevision = member.RoleRevision
            },
            SetSecurityUserPermission user => new
            {
                target, operation = 5, targetId, permissionKey = user.PermissionKey, decision = user.Decision, expectedRevision
            },
            CreateSecurityRole role => new { target, operation = 0, name = role.Name, isActive = role.IsActive },
            UpdateSecurityRole role => new { target, operation = 1, targetId, name = role.Name, expectedRevision },
            SetSecurityRoleActive role => new { target, operation = 2, targetId, isActive = role.IsActive, expectedRevision },
            SetSecurityRolePermission role => new
            {
                target, operation = 5, targetId, permissionKey = role.PermissionKey, decision = role.IsAssigned, expectedRevision
            },
            SecurityReviewedImport import => ImportBody(import),
            _ => throw new ArgumentException("Unsupported Security edit.", nameof(edit))
        };
        return JsonSerializer.SerializeToUtf8Bytes(body);
    }

    internal static void ValidateImport(SecurityTarget target, int targetId, string json)
    {
        if (target is not (SecurityTarget.User or SecurityTarget.Role) || targetId <= 0)
            throw new ArgumentException("Invalid Security import target.", nameof(targetId));
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumImportUtf8Bytes ||
            json.Contains('\0') || !FitsUtf8Limit(json))
            throw new ArgumentException("Invalid Security import text.", nameof(json));
    }

    private static bool FitsUtf8Limit(string json)
    {
        try
        {
            return Utf8.GetByteCount(json) <= MaximumImportUtf8Bytes;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static object ImportBody(SecurityReviewedImport import)
    {
        SecurityImportPreview preview = import.Preview;
        ValidateImport(preview.Target, preview.TargetId, import.Json);
        if (string.IsNullOrWhiteSpace(preview.CatalogDigest) || preview.CatalogDigest.Length > 256 ||
            preview.CatalogDigest.Contains('\0'))
            throw new ArgumentException("Invalid Security import catalog digest.", nameof(import));

        return new
        {
            targetType = (int)preview.Target,
            targetId = preview.TargetId,
            json = import.Json,
            expectedTargetRevision = preview.TargetRevision,
            expectedCatalogDigest = preview.CatalogDigest
        };
    }
}
