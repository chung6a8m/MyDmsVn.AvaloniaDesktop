using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.GoodsReceipts;

public sealed class ReceiptWriteService(IReceiptWriteApi api, WriteRecoveryCoordinator coordinator,
    IReceiptDraftWriteStore draftStore)
{
    public Task<ReceiptWriteResult> SubmitAsync(SessionSnapshot session, ReceiptDraftWrite draft,
        CancellationToken cancellationToken, WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null) =>
        SendAsync(session, draft, posting: false, cancellationToken, reservation, settlement);

    public Task<ReceiptWriteResult> PostAsync(SessionSnapshot session, ReceiptDraftWrite draft,
        CancellationToken cancellationToken, WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null) =>
        SendAsync(session, draft, posting: true, cancellationToken, reservation, settlement);

    private async Task<ReceiptWriteResult> SendAsync(SessionSnapshot session, ReceiptDraftWrite draft, bool posting,
        CancellationToken cancellationToken, WriteReservation? reservation, WriteSettlementHandoff? settlement)
    {
        var edit = draft.Snapshot;
        if (!MatchesScope(session, draft) || edit.PendingIdentity is not null || draft.Expected?.PendingIdentity is not null ||
            (draft.Expected is { } expected && (edit.ReceiptId, edit.OriginalVersion) != (expected.ReceiptId, expected.OriginalVersion)))
            return Rejected("GoodsReceipt.DraftUnavailable");
        if (edit.NeedsServerReview || draft.Expected?.NeedsServerReview == true)
            return Rejected("GoodsReceipt.ServerReviewRequired");

        var errors = edit.Validate(out var submission);
        if (submission is null)
            return new(new(RecoveryStatus.AdmissionRejected), errors);
        if (posting && submission.ReceiptId is null)
            return Rejected("GoodsReceipt.SaveDraftRequired");
        if (posting && submission.PreviewTotal is null)
            return Rejected("GoodsReceipt.ValuationOutOfRange");

        ReceiptWriteContext context;
        try
        {
            context = await api.ReadReceiptWriteContextAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException error)
        {
            return Rejected(error.Code ?? error.Failure.ToString());
        }

        var kind = posting ? "Receipt.Post" : submission.ReceiptId.HasValue ? "Receipt.Update" : "Receipt.Create";
        var grants = new Dictionary<string, SessionCapabilities>(StringComparer.Ordinal)
        {
            ["goods-receipts"] = new(context.CanRead, context.CanRead && context.CanWrite, context.CanRead && context.CanPost)
        };
        var assessment = WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, kind, session.Identity.UserId,
            context.Operation, grants);
        if (assessment != WriteCapabilityAssessment.Supported)
            return Rejected(assessment.ToString());

        var epoch = context.Operation!.DeploymentEpoch;
        var intent = posting
            ? api.PrepareReceiptPost(session, epoch, submission.ReceiptId!.Value, submission.OriginalVersion!)
            : api.PrepareReceiptWrite(session, epoch, submission);

        var admission = new ReceiptAdmission(api, posting ? submission : null);
        var persistence = new ReceiptDraftPersistence(draftStore, draft, posting ? null : submission);
        var recovery = await coordinator.SubmitPairedAsync(session, intent, admission, cancellationToken, reservation,
            settlement, persistence, evidence => MatchesDraftResult(submission, evidence)).ConfigureAwait(false);
        if (recovery.Status == RecoveryStatus.AdmissionRejected && admission.ErrorCode is { } code)
            return Rejected(code);
        if (recovery.Status == RecoveryStatus.AdmissionRejected &&
            admission.Current is { } current && current.Version != submission.OriginalVersion)
            return Rejected("GoodsReceipt.ConcurrencyConflict");

        return new(recovery, submission.MapErrors(recovery.SubmissionError));
    }

    public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, ReceiptDraftWrite draft,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null)
    {
        if (!OwnsScope(session, draft))
            return Task.FromResult(new RecoveryCheck(RecoveryStatus.DifferentActor));
        if (!TryMatchPending(draft, out var identity))
            return Task.FromResult(new RecoveryCheck(RecoveryStatus.Incompatible));

        var submission = draft.Snapshot.PendingSubmission;
        return coordinator.CheckKnownAsync(session, identity, cancellationToken, settlement,
            evidence => submission is not null && MatchesDraftResult(submission, evidence),
            new ReceiptDraftPersistence(draftStore, draft));
    }

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, ReceiptDraftWrite draft,
        RecoveryCheck reviewed, CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        OwnsScope(session, draft) && TryMatchPending(draft, out var identity) && reviewed.Certification?.Identity == identity
            ? coordinator.ConfirmKnownNotExecutedAsync(session, reviewed, new ReceiptAdmission(api, confirming: true),
                cancellationToken, settlement, new ReceiptDraftPersistence(draftStore, draft))
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private bool TryMatchPending(ReceiptDraftWrite draft, out PendingOperation pending)
    {
        var snapshot = draft.Snapshot;
        pending = snapshot.PendingIdentity!;
        if (draft.Saved is not null || snapshot.PendingIdentity is not { RequiresReceiptDraft: true } identity ||
            identity.TargetId != snapshot.ReceiptId || draft.Expected?.PendingIdentity != identity ||
            draft.Expected.OriginalVersion != snapshot.OriginalVersion)
            return false;

        try
        {
            if (identity.Kind == "Receipt.Post")
                return identity.TargetId is { } id && WriteIntent.IsRowVersion(snapshot.OriginalVersion) &&
                    api.FingerprintReceiptPost(id, snapshot.OriginalVersion!) == identity.Fingerprint;
            return snapshot.PendingSubmission is { } submission && submission.ReceiptId == identity.TargetId &&
                submission.OriginalVersion == snapshot.OriginalVersion &&
                api.FingerprintReceiptWrite(submission) == identity.Fingerprint;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool MatchesDraftResult(ReceiptSubmission submission, OperationEvidence evidence) =>
        evidence.Receipt is { } receipt && receipt.ReceiptId == evidence.ResultId && submission.MatchesDraft(receipt);

    private static bool MatchesScope(SessionSnapshot session, ReceiptDraftWrite draft) =>
        draft.Saved is null && draft.Key.StartsWith(ReceiptDrafts.KeyPrefix, StringComparison.Ordinal)
        && draft.Key.Length > ReceiptDrafts.KeyPrefix.Length && OwnsScope(session, draft);

    private static bool OwnsScope(SessionSnapshot session, ReceiptDraftWrite draft) =>
        draft.Scope.ActorUserId == session.Identity.UserId && draft.Scope.Profile == session.Profile.Name &&
        draft.Scope.Origin == PendingOperation.CanonicalOrigin(session.Profile.Origin);

    private static ReceiptWriteResult Rejected(string code) =>
        new(new(RecoveryStatus.AdmissionRejected), [new(null, null, code)]);

    private sealed class ReceiptAdmission(IReceiptWriteApi api, ReceiptSubmission? posting = null, bool confirming = false)
        : IWriteAdmission
    {
        internal ReceiptDetail? Current { get; private set; }
        internal string? ErrorCode { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Current = null;
            ErrorCode = null;
            if (!pending.RequiresReceiptDraft)
                return null;
            try
            {
                var baseline = await api.ReadReceiptWriteBaselineAsync(session, pending.TargetId, pending.Kind == "Receipt.Post",
                    cancellationToken).ConfigureAwait(false);
                if (!baseline.Authorized)
                    return Reject(nameof(WriteCapabilityAssessment.MissingPermission));
                if (!pending.TargetId.HasValue)
                    return new(null);
                if (baseline.Current is not { } current || current.ReceiptId != pending.TargetId)
                    return Reject("GoodsReceipt.NotFound");
                if (!WriteIntent.IsRowVersion(current.Version))
                    return Reject("GoodsReceipt.InvalidRowVersion");
                if (!confirming && current.Status != DocumentStatus.Draft)
                    return Reject("GoodsReceipt.AlreadyPosted");

                Current = current;
                if (posting is not null && current.Version == posting.OriginalVersion && !posting.MatchesDraft(current))
                    return Reject("GoodsReceipt.SaveDraftRequired");
                return new(current.Version);
            }
            catch (ClientApiException error)
            {
                return Reject(error.Code ?? error.Failure.ToString());
            }
        }

        private WriteAdmission? Reject(string code)
        {
            ErrorCode = code;
            return null;
        }
    }
}
