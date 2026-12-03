using System.Globalization;
using System.Security.Cryptography;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Recovery;

public enum RecoveryStatus
{
    Clear, PendingUnknown, DifferentActor, Incompatible, StorageUnavailable, Committed,
    CertifiedNotExecuted, AdmissionRejected, ClearedForNewIntent, OutsideFeature, SettledResultUnavailable
}

public sealed record RecoveryCheck(RecoveryStatus Status, long? ResultId = null)
{
    public Guid? OperationId { get; init; }
    public SaleDetail? Sale { get; internal init; }
    public SalesPostReceipt? SalesPost { get; internal init; }
    public ReceiptDetail? Receipt { get; internal init; }
    public GoodsReceiptPostResult? ReceiptPost { get; internal init; }
    public SecurityWriteResult? Security { get; internal init; }
    public SecurityIssue? SecurityIssue { get; internal init; }
    public string? Kind { get; internal init; }
    public long? TargetId { get; internal init; }
    public RecoveryCertificate? Certificate => Certification?.Certificate;
    public string? RejectionCode => Certificate?.RejectionCode;
    internal OperationEvidence? Certification { get; init; }
    internal long? SessionGeneration { get; init; }
    internal ClientApiError? SubmissionError { get; init; }
}

public sealed class WriteRecoveryCoordinator(ISessionClient sessionClient, IPendingOperationStore journal,
    IOperationRecoveryApi recovery, IOperationMutationApi mutation, IOperationAdmissionPolicy policy)
{
    public Task<RecoveryCheck> SubmitAsync(SessionSnapshot session, WriteIntent intent, IWriteAdmission admission,
        CancellationToken cancellationToken, WriteReservation? reservation = null,
        WriteSettlementHandoff? settlement = null,
        Func<PendingOperation, CancellationToken, Task>? persistSubmission = null) =>
        SubmitCoreAsync(session, intent, admission, cancellationToken, reservation, settlement, persistSubmission, null);

    internal Task<RecoveryCheck> SubmitSalesAsync(SessionSnapshot session, WriteIntent intent, IWriteAdmission admission,
        CancellationToken cancellationToken, WriteReservation? reservation, WriteSettlementHandoff? settlement,
        Func<PendingOperation, CancellationToken, Task>? persistSubmission, Func<OperationEvidence, bool> matchesSubmission) =>
        SubmitCoreAsync(session, intent, admission, cancellationToken, reservation, settlement, persistSubmission, matchesSubmission);

    internal Task<RecoveryCheck> SubmitPairedAsync(SessionSnapshot session, WriteIntent intent, IWriteAdmission admission,
        CancellationToken cancellationToken, WriteReservation? reservation, WriteSettlementHandoff? settlement,
        IPairedWritePersistence paired, Func<OperationEvidence, bool>? matchesSubmission = null) =>
        SubmitCoreAsync(session, intent, admission, cancellationToken, reservation, settlement, null, matchesSubmission, paired);

    private async Task<RecoveryCheck> SubmitCoreAsync(SessionSnapshot session, WriteIntent intent, IWriteAdmission admission,
        CancellationToken cancellationToken, WriteReservation? reservation, WriteSettlementHandoff? settlement,
        Func<PendingOperation, CancellationToken, Task>? persistSubmission, Func<OperationEvidence, bool>? matchesSubmission,
        IPairedWritePersistence? paired = null)
    {
        var pending = intent.Identity;
        var body = intent.TakeBody();
        if (body is null) return new(RecoveryStatus.AdmissionRejected);
        var reserved = false;
        try
        {
            if (!IsActive(session) || !Owns(session, pending))
                return new(RecoveryStatus.AdmissionRejected);
            if ((RequiresSubmittedSnapshot(pending) && matchesSubmission is null) ||
                (pending.RequiresPairedDraft && paired is null))
                return Identify(new(RecoveryStatus.OutsideFeature), pending);

            if (await journal.ReadAsync(pending.Origin, cancellationToken).ConfigureAwait(false) is not null)
                return new(RecoveryStatus.PendingUnknown);

            var admitted = await AdmitAsync(session, pending, admission, intent.OriginalVersion,
                confirming: false, cancellationToken).ConfigureAwait(false);
            if (admitted is null) return new(RecoveryStatus.AdmissionRejected);

            reservation?.RecordPrepared(pending);
            if (persistSubmission is not null)
                await persistSubmission(pending, cancellationToken).ConfigureAwait(false);
            if (!IsActive(session))
                return new(RecoveryStatus.AdmissionRejected);
            bool acquired = paired is null
                ? await journal.TryReserveAsync(pending, cancellationToken).ConfigureAwait(false)
                : await paired.TryReserveAsync(pending, cancellationToken).ConfigureAwait(false);
            if (!acquired)
                return new(RecoveryStatus.PendingUnknown);
            reserved = true;
            reservation?.RecordReserved(pending);

            // The durable record owns the ambiguity even if cancellation wins before HTTP starts.
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsActive(session)) return Identify(new(RecoveryStatus.PendingUnknown), pending);
                var result = await mutation.DispatchOnceAsync(admitted, pending, body, intent.OriginalVersion,
                    cancellationToken).ConfigureAwait(false);
                var outcome = await ObserveAsync(admitted, pending, result, cancellationToken, settlement, matchesSubmission, paired).ConfigureAwait(false);
                return Identify(outcome, pending);
            }
            catch (ClientApiException error)
            {
                var unknown = SecurityOperations.Includes(pending)
                    ? new RecoveryCheck(RecoveryStatus.PendingUnknown) { SecurityIssue = SecurityAdministrationService.SubmittedIssue(error) }
                    : new RecoveryCheck(RecoveryStatus.PendingUnknown) { SubmissionError = error.Error };
                return Identify(unknown, pending);
            }
            catch (OperationCanceledException)
            {
                return Identify(new(RecoveryStatus.PendingUnknown), pending);
            }
        }
        catch (ClientApiException)
        {
            return new(RecoveryStatus.AdmissionRejected);
        }
        catch (Exception error) when (IsStoreError(error))
        {
            var unavailable = new RecoveryCheck(RecoveryStatus.StorageUnavailable);
            return reserved ? Identify(unavailable, pending) : unavailable;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
        CheckCoreAsync(session, null, cancellationToken, null, null);

    public Task<RecoveryCheck> CheckMatchingAsync(SessionSnapshot session, Func<PendingOperation, bool> includes,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        CheckCoreAsync(session, includes, cancellationToken, settlement, null);

    private async Task<RecoveryCheck> CheckCoreAsync(SessionSnapshot session, Func<PendingOperation, bool>? includes,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement, Func<OperationEvidence, bool>? matchesSubmission,
        IPairedWritePersistence? paired = null)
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
            if ((RequiresSubmittedSnapshot(pending) && matchesSubmission is null) ||
                (pending.RequiresPairedDraft && paired is null) || (includes is not null && !includes(pending)))
                return Identify(new(RecoveryStatus.OutsideFeature), pending);
            var outcome = await recovery.ReadOutcomeAsync(session, pending, cancellationToken).ConfigureAwait(false);
            return await ObserveAsync(session, pending, outcome, cancellationToken, settlement, matchesSubmission, paired).ConfigureAwait(false);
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

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed,
        IWriteAdmission admission, CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        ConfirmNotExecutedCoreAsync(session, reviewed, admission, cancellationToken, settlement, allowAlreadySettled: false);

    internal Task<RecoveryCheck> ConfirmKnownNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed,
        IWriteAdmission admission, CancellationToken cancellationToken, WriteSettlementHandoff? settlement,
        IPairedWritePersistence? paired = null) =>
        ConfirmNotExecutedCoreAsync(session, reviewed, admission, cancellationToken, settlement, allowAlreadySettled: true, paired);

    private async Task<RecoveryCheck> ConfirmNotExecutedCoreAsync(SessionSnapshot session, RecoveryCheck reviewed,
        IWriteAdmission admission, CancellationToken cancellationToken, WriteSettlementHandoff? settlement, bool allowAlreadySettled,
        IPairedWritePersistence? paired = null)
    {
        if (reviewed.Status != RecoveryStatus.CertifiedNotExecuted || reviewed.Certification is not { } certified
            || reviewed.SessionGeneration != session.Generation || !IsActive(session) || !Owns(session, certified.Identity))
            return new(RecoveryStatus.PendingUnknown);

        var pending = certified.Identity;
        if (pending.RequiresPairedDraft && paired is null)
            return Identify(new(RecoveryStatus.OutsideFeature), pending);
        try
        {
            var stored = await journal.ReadAsync(pending.Origin, cancellationToken).ConfigureAwait(false);
            if (stored != pending && (pending.RequiresReceiptDraft || !allowAlreadySettled ||
                stored?.OperationId == pending.OperationId))
                return new(RecoveryStatus.PendingUnknown);

            var admitted = await AdmitAsync(session, pending, admission, originalVersion: null,
                confirming: true, cancellationToken).ConfigureAwait(false);
            if (admitted is null) return new(RecoveryStatus.PendingUnknown);

            // Recheck the certificate after reading the fresh baseline. A changed decision needs a new review.
            var observed = await recovery.ReadOutcomeAsync(admitted, pending, cancellationToken).ConfigureAwait(false);
            if (observed != certified || !IsActive(session))
                return new(RecoveryStatus.PendingUnknown);

            // A feature may retain a full exact identity in its own draft after the journal was settled.
            // A different journal entry is left alone, and the protected read still had to certify this identity.
            return (stored != pending || await SettleIfCurrentAsync(session, certified, settlement, cancellationToken, paired).ConfigureAwait(false))
                    && IsActive(session)
                ? Identify(new(RecoveryStatus.ClearedForNewIntent), pending)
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

    internal async Task<RecoveryCheck?> ReadSettledAsync(SessionSnapshot session, WriteSettlementHandoff settlement,
        Func<PendingOperation, bool> includes, IWriteAdmission admission, CancellationToken cancellationToken)
    {
        if (!IsActive(session)) return new(RecoveryStatus.PendingUnknown);
        bool found = false;
        foreach (var expected in settlement.Find(session, includes))
        {
            found = true;
            if (!IsActive(session)) break;

            var pending = expected.Identity;
            try
            {
                // The handoff preserves exact identity across generations. The protected
                // endpoint still has to authorize and reproduce its terminal outcome.
                var admitted = expected.State == OperationOutcomeState.CertifiedNotExecuted
                    ? await AdmitAsync(session, pending, admission, originalVersion: null, confirming: true, cancellationToken)
                        .ConfigureAwait(false)
                    : session;
                if (admitted is null || !IsActive(admitted))
                    continue;

                var observed = await recovery.ReadOutcomeAsync(admitted, pending, cancellationToken).ConfigureAwait(false);
                if (observed is not null && SameEvidence(observed, expected) && IsActive(admitted))
                    return Identify(expected.State == OperationOutcomeState.Committed
                        ? Committed(expected)
                        : new(RecoveryStatus.ClearedForNewIntent), pending);
            }
            catch (ClientApiException)
            {
                // Keep the handoff available without hiding other exact settlements.
            }
        }
        if (!IsActive(session)) return new(RecoveryStatus.PendingUnknown);
        // These entries were published after journal settlement. Missing readback
        // cannot resolve the original intent or imply a new durable pending entry.
        return found ? new(RecoveryStatus.SettledResultUnavailable) : null;
    }

    internal async Task<RecoveryCheck> CheckKnownAsync(SessionSnapshot session, PendingOperation expected,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement, Func<OperationEvidence, bool>? matchesSubmission = null,
        IPairedWritePersistence? paired = null)
    {
        if (!IsActive(session) || !Owns(session, expected))
            return new(RecoveryStatus.DifferentActor);
        try
        {
            expected.ValidateForRecovery();
        }
        catch (ArgumentException)
        {
            return new(RecoveryStatus.Incompatible);
        }

        if (expected.RequiresPairedDraft && paired is null)
            return Identify(new(RecoveryStatus.OutsideFeature), expected);

        var pending = await CheckCoreAsync(session, candidate => candidate == expected, cancellationToken, settlement, matchesSubmission, paired)
            .ConfigureAwait(false);
        if (pending.Status is not (RecoveryStatus.Clear or RecoveryStatus.OutsideFeature) || pending.OperationId == expected.OperationId)
            return pending;

        // A receipt stage and its fence are reserved and settled together. A
        // missing or different slot cannot authorize settlement of this draft.
        if (expected.RequiresReceiptDraft)
            return Identify(new(RecoveryStatus.PendingUnknown), expected);

        // The draft still owns this exact reference after a crash between a journal
        // commit and the editor saving its new baseline. This path is read-only.
        try
        {
            var observed = await recovery.ReadOutcomeAsync(session, expected, cancellationToken).ConfigureAwait(false);
            if (observed is null || observed.Identity != expected || !IsActive(session))
                return new(RecoveryStatus.SettledResultUnavailable);
            if (IsCommittedEvidence(expected, observed, matchesSubmission))
                return Identify(Committed(observed), expected);
            if (observed is { State: OperationOutcomeState.CertifiedNotExecuted, ResultId: null, Certificate: { } certificate }
                && IsCertificate(expected, certificate))
                return Identify(new(RecoveryStatus.CertifiedNotExecuted)
                {
                    Certification = observed, SessionGeneration = session.Generation
                }, expected);
        }
        catch (ClientApiException)
        {
            // Failure to read exact evidence leaves the draft unresolved.
        }
        return new(RecoveryStatus.SettledResultUnavailable);
    }

    private static bool SameEvidence(OperationEvidence observed, OperationEvidence expected)
    {
        if (observed with { Sale = null, Receipt = null } != expected with { Sale = null, Receipt = null })
            return false;
        return SameSale(observed.Sale, expected.Sale) && SameReceipt(observed.Receipt, expected.Receipt);
    }

    private static bool SameSale(SaleDetail? observed, SaleDetail? expected) =>
        observed is null || expected is null ? observed == expected :
            observed with { Lines = Array.Empty<SaleLine>() } == expected with { Lines = Array.Empty<SaleLine>() }
            && observed.Lines.SequenceEqual(expected.Lines);

    private static bool SameReceipt(ReceiptDetail? observed, ReceiptDetail? expected) =>
        observed is null || expected is null ? observed == expected :
            observed with { Lines = Array.Empty<ReceiptLine>() } == expected with { Lines = Array.Empty<ReceiptLine>() }
            && observed.Lines.SequenceEqual(expected.Lines);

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
        OperationEvidence? outcome, CancellationToken cancellationToken, WriteSettlementHandoff? settlement,
        Func<OperationEvidence, bool>? matchesSubmission, IPairedWritePersistence? paired)
    {
        if (outcome is null || outcome.Identity != pending || !IsActive(session))
            return new(RecoveryStatus.PendingUnknown);

        if (IsCommittedEvidence(pending, outcome, matchesSubmission)
            && await SettleIfCurrentAsync(session, outcome, settlement, cancellationToken, paired).ConfigureAwait(false)
            && IsActive(session))
            return Identify(Committed(outcome), pending);

        if (outcome is { State: OperationOutcomeState.CertifiedNotExecuted, ResultId: null, Certificate: { } certificate }
            && IsCertificate(pending, certificate))
            return Identify(new(RecoveryStatus.CertifiedNotExecuted)
            {
                Certification = outcome, SessionGeneration = session.Generation
            }, pending);

        return new(RecoveryStatus.PendingUnknown);
    }

    private static bool IsCommittedEvidence(PendingOperation pending, OperationEvidence outcome,
        Func<OperationEvidence, bool>? matchesSubmission) =>
        outcome is { State: OperationOutcomeState.Committed, ResultId: > 0, Certificate: null }
        && (!pending.TargetId.HasValue || pending.TargetId == outcome.ResultId)
        && (!SecurityOperations.Includes(pending) || outcome.Security is { } security
            && SecurityOperations.MatchesResult(pending.Kind, security))
        && (!RequiresSubmittedSnapshot(pending) || matchesSubmission?.Invoke(outcome) == true)
        && (pending.Kind != "Sales.Post" || outcome.SalesPost is { } post && post.SaleId == pending.TargetId
            && WriteIntent.IsRowVersion(post.Version))
        && (!pending.RequiresReceiptDraft || pending.Kind != "Receipt.Post" ||
            outcome.ReceiptPost is { PostedAtUtc.Offset.Ticks: 0 } receipt && receipt.ReceiptId == pending.TargetId);

    private static bool RequiresSubmittedSnapshot(PendingOperation pending) =>
        pending.RequiresSalesSnapshot || (pending.RequiresReceiptDraft && pending.Kind != "Receipt.Post");

    private static RecoveryCheck Committed(OperationEvidence evidence) => new(RecoveryStatus.Committed, evidence.ResultId)
    {
        Sale = evidence.Sale,
        SalesPost = evidence.SalesPost,
        Receipt = evidence.Receipt,
        ReceiptPost = evidence.ReceiptPost,
        Security = evidence.Security
    };

    private Task<bool> SettleIfCurrentAsync(SessionSnapshot session, OperationEvidence evidence,
        WriteSettlementHandoff? settlement, CancellationToken cancellationToken, IPairedWritePersistence? paired)
    {
        return paired is null
            ? journal.TrySettleAsync(evidence.Identity, CommitIfCurrent, cancellationToken)
            : paired.TrySettleAsync(evidence, CommitIfCurrent, cancellationToken);

        bool CommitIfCurrent(Action commit) => sessionClient.TryRunIfCurrent(session, () =>
        {
            commit();
            // Record only after commit succeeds and before the session guard is released.
            settlement?.Record(session, evidence);
        });
    }

    private bool IsActive(SessionSnapshot session) =>
        sessionClient.Current is { } active && SameGeneration(active, session);

    private static bool SameGeneration(SessionSnapshot left, SessionSnapshot right) =>
        left.Generation == right.Generation && left.Profile == right.Profile
        && left.Identity.UserId == right.Identity.UserId;

    private static bool Owns(SessionSnapshot session, PendingOperation pending) =>
        session.Identity.UserId == pending.ActorUserId &&
        PendingOperation.CanonicalOrigin(session.Profile.Origin) == pending.Origin;

    private static bool IsStoreError(Exception error) => error is IOException or UnauthorizedAccessException;

    private static RecoveryCheck Identify(RecoveryCheck result, PendingOperation pending) => result with
    {
        OperationId = pending.OperationId, Kind = pending.Kind, TargetId = pending.TargetId
    };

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
