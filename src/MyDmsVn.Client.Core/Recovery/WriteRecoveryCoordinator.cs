using System.Globalization;
using System.Security.Cryptography;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Recovery;

public enum RecoveryStatus
{
    Clear, PendingUnknown, DifferentActor, Incompatible, StorageUnavailable, Committed,
    CertifiedNotExecuted, AdmissionRejected, ClearedForNewIntent
}

public sealed record RecoveryCheck(RecoveryStatus Status, long? ResultId = null)
{
    internal OperationEvidence? Certification { get; init; }
    internal long? SessionGeneration { get; init; }
}

public sealed class WriteRecoveryCoordinator(ISessionClient sessionClient, IPendingOperationStore journal,
    IOperationRecoveryApi recovery, IOperationMutationApi mutation, IOperationAdmissionPolicy policy)
{
    public async Task<RecoveryCheck> SubmitAsync(SessionSnapshot session, WriteIntent intent, IWriteAdmission admission,
        CancellationToken cancellationToken)
    {
        var pending = intent.Identity;
        var body = intent.TakeBody();
        if (body is null) return new(RecoveryStatus.AdmissionRejected);
        try
        {
            if (!IsActive(session) || !Owns(session, pending))
                return new(RecoveryStatus.AdmissionRejected);

            if (await journal.ReadAsync(pending.Origin, cancellationToken).ConfigureAwait(false) is not null)
                return new(RecoveryStatus.PendingUnknown);

            var admitted = await AdmitAsync(session, pending, admission, intent.OriginalVersion,
                confirming: false, cancellationToken).ConfigureAwait(false);
            if (admitted is null) return new(RecoveryStatus.AdmissionRejected);

            if (!await journal.TryReserveAsync(pending, cancellationToken).ConfigureAwait(false))
                return new(RecoveryStatus.PendingUnknown);

            // The durable record owns the ambiguity even if cancellation wins before HTTP starts.
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsActive(session)) return new(RecoveryStatus.PendingUnknown);
                var result = await mutation.DispatchOnceAsync(admitted, pending, body, intent.OriginalVersion,
                    cancellationToken).ConfigureAwait(false);
                return await ObserveAsync(admitted, pending, result, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (error is ClientApiException or OperationCanceledException)
            {
                return new(RecoveryStatus.PendingUnknown);
            }
        }
        catch (ClientApiException)
        {
            return new(RecoveryStatus.AdmissionRejected);
        }
        catch (Exception error) when (IsStoreError(error))
        {
            return new(RecoveryStatus.StorageUnavailable);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    public async Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken cancellationToken)
    {
        if (!IsActive(session)) return new(RecoveryStatus.PendingUnknown);
        try
        {
            var pending = await journal.ReadAsync(PendingOperation.CanonicalOrigin(session.Profile.Origin),
                cancellationToken).ConfigureAwait(false);
            if (!IsActive(session)) return new(RecoveryStatus.PendingUnknown);
            if (pending is null) return new(RecoveryStatus.Clear);
            if (!Owns(session, pending)) return new(RecoveryStatus.DifferentActor);
            try
            {
                pending.ValidateForRecovery();
            }
            catch (ArgumentException)
            {
                return new(RecoveryStatus.Incompatible);
            }
            var outcome = await recovery.ReadOutcomeAsync(session, pending, cancellationToken).ConfigureAwait(false);
            return await ObserveAsync(session, pending, outcome, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException)
        {
            return new(RecoveryStatus.PendingUnknown);
        }
        catch (Exception error) when (IsStoreError(error))
        {
            return new(RecoveryStatus.StorageUnavailable);
        }
    }

    public async Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed,
        IWriteAdmission admission, CancellationToken cancellationToken)
    {
        if (reviewed.Status != RecoveryStatus.CertifiedNotExecuted || reviewed.Certification is not { } certified
            || reviewed.SessionGeneration != session.Generation || !IsActive(session) || !Owns(session, certified.Identity))
            return new(RecoveryStatus.PendingUnknown);

        var pending = certified.Identity;
        try
        {
            if (await journal.ReadAsync(pending.Origin, cancellationToken).ConfigureAwait(false) != pending)
                return new(RecoveryStatus.PendingUnknown);

            var admitted = await AdmitAsync(session, pending, admission, originalVersion: null,
                confirming: true, cancellationToken).ConfigureAwait(false);
            if (admitted is null) return new(RecoveryStatus.PendingUnknown);

            // Recheck the certificate after reading the fresh baseline. A changed decision needs a new review.
            var observed = await recovery.ReadOutcomeAsync(admitted, pending, cancellationToken).ConfigureAwait(false);
            if (observed != certified || !IsActive(session))
                return new(RecoveryStatus.PendingUnknown);

            return await SettleIfCurrentAsync(session, pending, cancellationToken).ConfigureAwait(false)
                    && IsActive(session)
                ? new(RecoveryStatus.ClearedForNewIntent)
                : new(RecoveryStatus.PendingUnknown);
        }
        catch (ClientApiException)
        {
            return new(RecoveryStatus.PendingUnknown);
        }
        catch (Exception error) when (IsStoreError(error))
        {
            return new(RecoveryStatus.StorageUnavailable);
        }
    }

    private async Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending,
        IWriteAdmission admission, string? originalVersion, bool confirming, CancellationToken cancellationToken)
    {
        var baseline = await admission.ReadAuthorizedBaselineAsync(session, pending, cancellationToken).ConfigureAwait(false);
        if (!IsActive(session) || !BaselineMatches(baseline)) return null;

        var admitted = await policy.AdmitAsync(session, pending, baseline!.MasterFeatureWriteGranted,
            cancellationToken).ConfigureAwait(false);
        if (admitted is null || !SameGeneration(session, admitted) || !IsActive(admitted))
            return null;

        if (pending.Protocol != "master-write-v1" || ReferenceEquals(session, admitted)) return admitted;

        // Master feature permissions come from the feature. Check them again if admission refreshed its lease.
        baseline = await admission.ReadAuthorizedBaselineAsync(admitted, pending, cancellationToken).ConfigureAwait(false);
        if (!IsActive(admitted) || !BaselineMatches(baseline)) return null;

        var checkedAgain = await policy.AdmitAsync(admitted, pending, baseline!.MasterFeatureWriteGranted,
            cancellationToken).ConfigureAwait(false);
        return ReferenceEquals(checkedAgain, admitted) && IsActive(admitted) ? admitted : null;

        bool BaselineMatches(WriteAdmission? observed)
        {
            if (observed is null) return false;
            if (!confirming) return string.Equals(observed.CurrentVersion, originalVersion, StringComparison.Ordinal);
            if (WriteIntent.RequiresRowVersion(pending)) return WriteIntent.IsRowVersion(observed.CurrentVersion);
            return !pending.TargetId.HasValue || !string.IsNullOrEmpty(observed.CurrentVersion);
        }
    }

    private async Task<RecoveryCheck> ObserveAsync(SessionSnapshot session, PendingOperation pending,
        OperationEvidence? outcome, CancellationToken cancellationToken)
    {
        if (outcome is null || outcome.Identity != pending || !IsActive(session))
            return new(RecoveryStatus.PendingUnknown);

        if (outcome is { State: OperationOutcomeState.Committed, ResultId: > 0, Certificate: null }
            && (!pending.TargetId.HasValue || pending.TargetId == outcome.ResultId)
            && await SettleIfCurrentAsync(session, pending, cancellationToken).ConfigureAwait(false)
            && IsActive(session))
            return new(RecoveryStatus.Committed, outcome.ResultId);

        if (outcome is { State: OperationOutcomeState.CertifiedNotExecuted, ResultId: null, Certificate: { } certificate }
            && IsCertificate(pending, certificate))
            return new(RecoveryStatus.CertifiedNotExecuted) { Certification = outcome, SessionGeneration = session.Generation };

        return new(RecoveryStatus.PendingUnknown);
    }

    private Task<bool> SettleIfCurrentAsync(SessionSnapshot session, PendingOperation pending,
        CancellationToken cancellationToken) =>
        journal.TrySettleAsync(pending, commit => sessionClient.TryRunIfCurrent(session, commit), cancellationToken);

    private bool IsActive(SessionSnapshot session) =>
        sessionClient.Current is { } active && SameGeneration(active, session);

    private static bool SameGeneration(SessionSnapshot left, SessionSnapshot right) =>
        left.Generation == right.Generation && left.Profile == right.Profile
        && left.Identity.UserId == right.Identity.UserId;

    private static bool Owns(SessionSnapshot session, PendingOperation pending) =>
        session.Identity.UserId == pending.ActorUserId &&
        PendingOperation.CanonicalOrigin(session.Profile.Origin) == pending.Origin;

    private static bool IsStoreError(Exception error) => error is IOException or UnauthorizedAccessException;

    private static bool IsCertificate(PendingOperation pending, RecoveryCertificate certificate) =>
        pending.IsCurrentProtocol && Guid.TryParseExact(certificate.DecisionId, "D", out var decision) && decision.ToString("D") == certificate.DecisionId
        && PendingOperation.IsUuidV4(decision)
        && certificate.CaseId is { Length: > 0 and <= 128 }
        && certificate.CaseId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
        && DateTime.TryParseExact(certificate.DecidedAtUtc, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
        && (certificate.RejectionCode is null || certificate.RejectionCode == "Catalog.ConcurrencyConflict"
            && pending.Protocol == "master-write-v1" && pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal)
            && pending.TargetId.HasValue && certificate.CaseId == $"rv-conflict-{pending.OperationId:D}");
}
