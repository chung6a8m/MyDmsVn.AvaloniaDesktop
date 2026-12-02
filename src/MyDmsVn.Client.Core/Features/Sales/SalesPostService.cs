using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed class SalesPostService(ISalesPostApi api, WriteRecoveryCoordinator coordinator)
{
    public async Task<SalesWriteResult> SubmitAsync(SessionSnapshot session, long saleId, string originalVersion,
        CancellationToken cancellationToken, WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null,
        Func<PendingOperation, CancellationToken, Task>? persistSubmission = null)
    {
        if (saleId <= 0 || !WriteIntent.IsRowVersion(originalVersion))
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
        var result = await coordinator.SubmitAsync(session, intent, admission, cancellationToken,
            reservation, settlement, persistSubmission).ConfigureAwait(false);
        // A store error may have happened after commit. Only fresh read-back can
        // establish that the staged draft reference has no durable reservation.
        if (result.Status == RecoveryStatus.StorageUnavailable &&
            reservation is { ReservedOperationId: null } && reservation.PreparedOperationId == intent.Identity.OperationId &&
            await coordinator.IsReservationAbsentAsync(intent.Identity, cancellationToken).ConfigureAwait(false))
            reservation.RecordConfirmedAbsence();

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
        string originalVersion, CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        MatchesIntent(identity, originalVersion)
            ? coordinator.CheckKnownAsync(session, identity, cancellationToken, settlement)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.Incompatible));

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, PendingOperation identity,
        string originalVersion, RecoveryCheck reviewed, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null) =>
        MatchesIntent(identity, originalVersion) && reviewed.Certification?.Identity == identity
            ? coordinator.ConfirmKnownNotExecutedAsync(session, reviewed, new PostAdmission(api, confirming: true),
                cancellationToken, settlement)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private bool MatchesIntent(PendingOperation identity, string originalVersion) =>
        Includes(identity) && identity.TargetId is > 0 and long saleId && WriteIntent.IsRowVersion(originalVersion)
        && api.FingerprintSalesPost(saleId, originalVersion) == identity.Fingerprint;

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
