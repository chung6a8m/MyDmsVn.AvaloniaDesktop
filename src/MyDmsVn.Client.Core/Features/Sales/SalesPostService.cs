using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed class SalesPostService(ISalesPostApi api, WriteRecoveryCoordinator coordinator,
    ISalesPostDraftStore draftStore)
{
    public async Task<SalesWriteResult> SubmitAsync(SessionSnapshot session, long saleId, string originalVersion,
        CancellationToken cancellationToken, WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null,
        SalesPostDraft? draft = null)
    {
        if (draft is null || !MatchesScope(session, draft))
            return Rejected("Sales.PostDraftUnavailable");
        if (saleId <= 0 || !WriteIntent.IsRowVersion(originalVersion) ||
            draft.Snapshot.SaleId != saleId || draft.Snapshot.OriginalVersion != originalVersion)
            return Rejected("Sales.InvalidRowVersion");

        SalesWriteContext context;
        try
        {
            context = await api.ReadSalesPostContextAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException error)
        {
            return Rejected(error.Code ?? error.Failure.ToString());
        }

        var grants = new Dictionary<string, SessionCapabilities>(StringComparer.Ordinal)
        {
            ["sales"] = new(context.CanRead, false, context.CanRead && context.CanPost)
        };
        var assessment = WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Post",
            session.Identity.UserId, context.Operation, grants);
        if (assessment != WriteCapabilityAssessment.Supported)
            return Rejected(assessment.ToString());

        var intent = api.PrepareSalesPost(session, context.Operation!.DeploymentEpoch, saleId, originalVersion);
        var admission = new PostAdmission(api);
        var result = await coordinator.SubmitPairedAsync(session, intent, admission, cancellationToken,
            reservation, settlement, new SalesPostPersistence(draftStore, draft)).ConfigureAwait(false);
        if (result.Status == RecoveryStatus.AdmissionRejected)
        {
            if (admission.ErrorCode is { } error)
                return Rejected(error);
            if (admission.CurrentVersion is { } currentVersion && currentVersion != originalVersion)
                return Rejected("SalesReceipt.ConcurrencyConflict");
        }
        return new(result, MapSubmissionErrors(result.SubmissionError));
    }

    public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, PendingOperation identity,
        string originalVersion, CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null,
        SalesPostDraft? draft = null)
    {
        if (identity.ActorUserId != session.Identity.UserId ||
            identity.Origin != PendingOperation.CanonicalOrigin(session.Profile.Origin))
            return Task.FromResult(new RecoveryCheck(RecoveryStatus.DifferentActor));
        return draft is not null && MatchesScope(session, draft) && MatchesIntent(identity, originalVersion, draft)
            ? coordinator.CheckKnownAsync(session, identity, cancellationToken, settlement, paired: new SalesPostPersistence(draftStore, draft))
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.Incompatible));
    }

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, PendingOperation identity,
        string originalVersion, RecoveryCheck reviewed, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null, SalesPostDraft? draft = null) =>
        draft is not null && MatchesScope(session, draft) && MatchesIntent(identity, originalVersion, draft) && reviewed.Certification?.Identity == identity
            ? coordinator.ConfirmKnownNotExecutedAsync(session, reviewed, new PostAdmission(api, confirming: true),
                cancellationToken, settlement, new SalesPostPersistence(draftStore, draft))
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private bool MatchesIntent(PendingOperation identity, string originalVersion, SalesPostDraft draft) =>
        Includes(identity) && identity.TargetId is > 0 and long saleId && WriteIntent.IsRowVersion(originalVersion)
        && draft.Snapshot.PendingIdentity == identity && draft.Snapshot.OriginalVersion == originalVersion
        && draft.Expected?.PendingIdentity == identity && draft.Expected.OriginalVersion == originalVersion
        && api.FingerprintSalesPost(saleId, originalVersion) == identity.Fingerprint;

    private static bool MatchesScope(SessionSnapshot session, SalesPostDraft draft) =>
        draft.Saved is null && draft.Scope.Profile == session.Profile.Name
        && draft.Scope.ActorUserId == session.Identity.UserId
        && draft.Scope.Origin == PendingOperation.CanonicalOrigin(session.Profile.Origin);

    private static bool Includes(PendingOperation identity) =>
        identity.Protocol == "web5-resolution-v1" && identity.Kind == "Sales.Post";

    private static IReadOnlyList<SalesFieldError> MapSubmissionErrors(ClientApiError? error) =>
        error is null ? [] : error.Details.Select(detail => detail.Code).Prepend(error.Code)
            .Where(SalesFieldError.IsCode).Distinct(StringComparer.Ordinal)
            .Select(code => new SalesFieldError(null, null, code)).ToArray();

    private static SalesWriteResult Rejected(string code) =>
        new(new(RecoveryStatus.AdmissionRejected), [new(null, null, code)]);

    private sealed class PostAdmission(ISalesPostApi api, bool confirming = false) : IWriteAdmission
    {
        internal string? CurrentVersion { get; private set; }
        internal string? ErrorCode { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            CurrentVersion = null;
            ErrorCode = null;
            if (!Includes(pending) || pending.TargetId is not { } saleId)
                return null;
            try
            {
                var baseline = await api.ReadSalesPostBaselineAsync(session, saleId, cancellationToken).ConfigureAwait(false);
                if (!baseline.Authorized)
                    ErrorCode = nameof(WriteCapabilityAssessment.MissingPermission);
                else if (baseline.Current is not { } sale || sale.SaleId != saleId)
                    ErrorCode = "SalesReceipt.NotFound";
                else if (!confirming && sale.Status != DocumentStatus.Draft)
                    ErrorCode = "SalesReceipt.DraftRequired";
                else if (!WriteIntent.IsRowVersion(sale.Version))
                    ErrorCode = "Sales.InvalidRowVersion";
                else
                {
                    CurrentVersion = sale.Version;
                    return new(sale.Version);
                }
            }
            catch (ClientApiException error)
            {
                ErrorCode = error.Code ?? error.Failure.ToString();
            }
            return null;
        }
    }
}
