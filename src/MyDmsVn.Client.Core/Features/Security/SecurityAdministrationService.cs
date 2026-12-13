using System.Globalization;
using System.Text;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Security;

public sealed class SecurityAdministrationService(ISecurityApi api, ISessionClient sessionClient,
    WriteRecoveryCoordinator recovery)
{
    public async Task<WriteCapabilityAssessment> AssessAsync(SessionSnapshot session, string kind,
        CancellationToken cancellationToken)
    {
        var (assessment, _) = await AssessReviewAsync(session, kind, cancellationToken).ConfigureAwait(false);
        return assessment;
    }

    public Task<(WriteCapabilityAssessment Assessment, Guid? DeploymentEpoch)> AssessReviewAsync(SessionSnapshot session,
        string kind, CancellationToken cancellationToken) =>
        SecurityOperations.Kinds.Contains(kind, StringComparer.Ordinal)
            ? ReadCapabilityAsync(session, kind, cancellationToken)
            : Task.FromResult<(WriteCapabilityAssessment, Guid?)>((WriteCapabilityAssessment.UnsupportedKind, null));

    public async Task<SecurityReviewedImport> PreviewImportAsync(SessionSnapshot session, SecurityTarget target,
        int targetId, string json, CancellationToken cancellationToken)
    {
        if (target is not (SecurityTarget.User or SecurityTarget.Role) || targetId <= 0 || string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Select a target and enter the import JSON.");

        var context = await api.ReadOperationContextAsync(session, cancellationToken).ConfigureAwait(false);
        var preview = await api.PreviewImportAsync(session, target, targetId, json, cancellationToken).ConfigureAwait(false);
        if (preview.Target != target || preview.TargetId != targetId || preview.TargetRevision < 0)
            throw new ClientApiException(ApiFailure.InvalidResponse);

        // Preview remains a read when the deployment does not admit master-write. Applying it
        // requires the deployment epoch observed before the preview request.
        RequireCurrent(session, cancellationToken);
        var epoch = context is { Protocol: "master-write-v1" } && context.ActorUserId == session.Identity.UserId
            && context.DeploymentEpoch != Guid.Empty ? context.DeploymentEpoch : (Guid?)null;
        return new(session, epoch, json, preview);
    }

    public async Task<RecoveryCheck> SubmitAsync(SessionSnapshot session, SecurityEdit edit,
        CancellationToken cancellationToken, Guid? reviewedEpoch = null)
    {
        if (!ValidEdit(edit))
            return Rejected(SecurityIssue.InvalidEdit);
        if (edit is SecurityReviewedImport import && !SameSession(import.Session, session))
            return Rejected(SecurityIssue.PreviewStale);

        try
        {
            var (assessment, epoch) = await ReadCapabilityAsync(session, edit.Kind, cancellationToken).ConfigureAwait(false);
            if (assessment != WriteCapabilityAssessment.Supported || epoch is null)
                return Rejected(assessment == WriteCapabilityAssessment.MissingPermission
                    ? SecurityIssue.PermissionDenied : SecurityIssue.CapabilityUnavailable);
            if (reviewedEpoch.HasValue && reviewedEpoch != epoch)
                return Rejected(SecurityIssue.CapabilityUnavailable);
            if (edit is SecurityReviewedImport preview && preview.DeploymentEpoch != epoch)
                return Rejected(SecurityIssue.PreviewStale);

            var intent = api.PrepareWrite(session, epoch.Value, edit);
            var admission = new Admission(api, edit);
            var result = await recovery.SubmitAsync(session, intent, admission, cancellationToken).ConfigureAwait(false);
            // Keep unknown writes behind the shared barrier even if the HTTP response described a conflict.
            return result.Status == RecoveryStatus.AdmissionRejected
                ? result with { SecurityIssue = admission.Issue ?? SecurityIssue.CapabilityUnavailable }
                : result;
        }
        catch (ClientApiException error)
        {
            return Rejected(Classify(error));
        }
    }

    public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
        recovery.CheckMatchingAsync(session, SecurityOperations.Includes, cancellationToken);

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed,
        CancellationToken cancellationToken) =>
        reviewed.Certification is { } certified && SecurityOperations.Includes(certified.Identity)
            ? recovery.ConfirmNotExecutedAsync(session, reviewed, new Admission(api, edit: null, reviewed.RejectionCode), cancellationToken)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private async Task<(WriteCapabilityAssessment Assessment, Guid? Epoch)> ReadCapabilityAsync(SessionSnapshot session,
        string kind, CancellationToken cancellationToken)
    {
        var context = await api.ReadOperationContextAsync(session, cancellationToken).ConfigureAwait(false);
        bool granted = await api.CheckPermissionAsync(session, SecurityOperations.ManagePermission(SecurityOperations.TargetFor(kind)),
            cancellationToken).ConfigureAwait(false);
        RequireCurrent(session, cancellationToken);
        return (WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, kind, session.Identity.UserId,
            context, session.Capabilities, granted), context?.DeploymentEpoch);
    }

    private void RequireCurrent(SessionSnapshot session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (sessionClient.Current is not { } active || !SameSession(session, active))
            throw new OperationCanceledException("The security session changed.");
    }

    private static bool SameSession(SessionSnapshot left, SessionSnapshot right) =>
        left.Generation == right.Generation && left.Profile == right.Profile && left.Identity.UserId == right.Identity.UserId;

    private static bool ValidEdit(SecurityEdit edit) => edit.TargetId is not <= 0 && edit.ExpectedRevision is not < 0
        && edit switch
        {
            CreateSecurityUser user => Name(user.Username) && Name(user.DisplayName) && OptionalText(user.Email, 254)
                && Password(user.Password),
            UpdateSecurityUser user => Name(user.Username) && Name(user.DisplayName) && OptionalText(user.Email, 254),
            SetSecurityUserPassword user => Password(user.Password),
            SetSecurityUserMembership user => user.RoleId > 0 && user.RoleRevision >= 0,
            SetSecurityUserPermission user => Name(user.PermissionKey),
            CreateSecurityRole role => Name(role.Name),
            UpdateSecurityRole role => Name(role.Name),
            SetSecurityRolePermission role => Name(role.PermissionKey),
            _ => true
        };

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static bool Name(string value) => !string.IsNullOrWhiteSpace(value) && OptionalText(value, 100);
    private static bool Password(string value) => !string.IsNullOrEmpty(value) && OptionalText(value, 72, maximumBytes: 72);

    private static bool OptionalText(string? value, int maximumLength, int maximumBytes = int.MaxValue)
    {
        if (value is null)
            return true;
        if (value.Length > maximumLength || value.Contains('\0'))
            return false;
        try
        {
            return StrictUtf8.GetByteCount(value) <= maximumBytes;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static RecoveryCheck Rejected(SecurityIssue issue) => new(RecoveryStatus.AdmissionRejected) { SecurityIssue = issue };

    private static SecurityIssue Classify(ClientApiException error) => SubmittedIssue(error) ?? SecurityIssue.BaselineUnavailable;

    internal static SecurityIssue? SubmittedIssue(ClientApiException error) =>
        error.Failure is ApiFailure.Forbidden or ApiFailure.Unauthorized ? SecurityIssue.PermissionDenied : Classify(error.Code);

    private static SecurityIssue? Classify(string? code) => code switch
    {
        "Security.RevisionConflict" => SecurityIssue.RevisionConflict,
        "Security.ImportCatalogChanged" or "Security.ImportDecisionConflict" or "Security.ImportTargetUnavailable"
            => SecurityIssue.PreviewStale,
        _ => null
    };

    private sealed class Admission(ISecurityApi api, SecurityEdit? edit, string? rejectionCode = null) : IWriteAdmission
    {
        public SecurityIssue? Issue { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Issue = null;
            if (!SecurityOperations.Includes(pending) || edit is not null &&
                (edit.Kind != pending.Kind || edit.TargetId != pending.TargetId))
                return Reject(SecurityIssue.InvalidEdit);

            try
            {
                var target = SecurityOperations.TargetFor(pending.Kind);
                string permission = SecurityOperations.ManagePermission(target);
                if (!await api.CheckPermissionAsync(session, permission, cancellationToken).ConfigureAwait(false))
                    return Reject(SecurityIssue.PermissionDenied);

                long? revision = null;
                if (pending.TargetId is { } id)
                {
                    revision = target == SecurityTarget.User
                        ? (await api.ReadUsersAsync(session, cancellationToken).ConfigureAwait(false))
                            .SingleOrDefault(user => user.UserId == id)?.AssignmentRevision
                        : (await api.ReadRolesAsync(session, cancellationToken).ConfigureAwait(false))
                            .SingleOrDefault(role => role.RoleId == id)?.AssignmentRevision;
                    if (revision is null)
                        return Reject(SecurityIssue.BaselineUnavailable);
                    if (edit is not null && revision != edit.ExpectedRevision)
                        return Reject(SecurityIssue.RevisionConflict);
                }

                if (edit is SetSecurityUserMembership membership)
                {
                    var roles = await api.ReadRolesAsync(session, cancellationToken).ConfigureAwait(false);
                    var role = roles.SingleOrDefault(row => row.RoleId == membership.RoleId);
                    if (role is null)
                        return Reject(SecurityIssue.BaselineUnavailable);
                    if (role.AssignmentRevision != membership.RoleRevision)
                        return Reject(SecurityIssue.RevisionConflict);
                }
                if (rejectionCode == "Security.RevisionConflict" && pending.Kind == "Security.User.SetMembership")
                {
                    if (pending.RelatedSecurityRoleId is not { } roleId
                        || !(await api.ReadRolesAsync(session, cancellationToken).ConfigureAwait(false))
                            .Any(role => role.RoleId == roleId))
                        return Reject(SecurityIssue.BaselineUnavailable);
                }
                if (edit is SecurityReviewedImport import)
                {
                    var latest = await api.PreviewImportAsync(session, import.Target, import.Preview.TargetId, import.Json,
                        cancellationToken).ConfigureAwait(false);
                    if (latest.Target != import.Target || latest.TargetId != import.TargetId
                        || latest.SchemaVersion != import.Preview.SchemaVersion || latest.TargetRevision != revision
                        || latest.CatalogDigest != import.Preview.CatalogDigest
                        || !latest.Entries.SequenceEqual(import.Preview.Entries)
                        || !latest.Additions.SequenceEqual(import.Preview.Additions))
                        return Reject(SecurityIssue.PreviewStale);
                }

                return new(revision?.ToString(CultureInfo.InvariantCulture), MasterFeatureWriteGranted: true);
            }
            catch (ClientApiException error)
            {
                return Reject(Classify(error));
            }
        }

        private WriteAdmission? Reject(SecurityIssue issue)
        {
            Issue = issue;
            return null;
        }
    }
}
