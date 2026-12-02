using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed class SalesDraftService(ISalesWriteApi api, WriteRecoveryCoordinator coordinator)
{
    private sealed class SalesAdmission(ISalesWriteApi api, bool confirming = false) : IWriteAdmission
    {
        internal SaleDetail? Current { get; private set; }
        internal string? ErrorCode { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Current = null;
            ErrorCode = null;
            if (!Includes(pending))
                return null;
            try
            {
                var baseline = await api.ReadSalesWriteBaselineAsync(session, pending.TargetId, cancellationToken).ConfigureAwait(false);
                if (!baseline.Authorized)
                {
                    ErrorCode = nameof(WriteCapabilityAssessment.MissingPermission);
                    return null;
                }
                if (!pending.TargetId.HasValue)
                    return new(null);
                if (baseline.Current is not { } current || current.SaleId != pending.TargetId)
                {
                    ErrorCode = "SalesReceipt.NotFound";
                    return null;
                }
                if ((!confirming && current.Status != DocumentStatus.Draft) || !WriteIntent.IsRowVersion(current.Version))
                {
                    ErrorCode = "SalesReceipt.DraftRequired";
                    return null;
                }
                Current = current;
                return new(current.Version);
            }
            catch (ClientApiException error)
            {
                ErrorCode = error.Code ?? error.Failure.ToString();
                return null;
            }
        }
    }

    public async Task<SalesWriteResult> SubmitAsync(SessionSnapshot session, SalesSubmission submission, CancellationToken cancellationToken,
        WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null,
        Func<PendingOperation, CancellationToken, Task>? persistSubmission = null)
    {
        SalesWriteContext context;
        try
        {
            context = await api.ReadSalesWriteContextAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException error)
        {
            return Rejected(error.Code ?? error.Failure.ToString());
        }

        var kind = submission.SaleId.HasValue ? "Sales.Update" : "Sales.Create";
        var grants = new Dictionary<string, SessionCapabilities>(StringComparer.Ordinal)
        {
            ["sales"] = new(context.CanRead, context.CanRead && context.CanWrite, false)
        };
        var assessment = WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, kind,
            session.Identity.UserId, context.Operation, grants);
        if (assessment != WriteCapabilityAssessment.Supported)
            return Rejected(assessment.ToString());

        WriteIntent intent = api.PrepareSalesWrite(session, context.Operation!.DeploymentEpoch, submission);
        var admission = new SalesAdmission(api);
        var result = await coordinator.SubmitSalesAsync(session, intent, admission, cancellationToken, reservation, settlement,
            persistSubmission, evidence => MatchesResult(submission, evidence))
            .ConfigureAwait(false);
        if (result.Status == RecoveryStatus.AdmissionRejected)
        {
            if (admission.ErrorCode is { } error)
                return Rejected(error);
            if (admission.Current is { } current && current.Version != submission.OriginalVersion)
                return Rejected("SalesReceipt.ConcurrencyConflict");
        }
        return new(result, submission.MapErrors(result.SubmissionError));
    }

    public Task<RecoveryCheck> CheckAsync(SessionSnapshot session, PendingOperation identity, SalesSubmission submission,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        Includes(identity)
            ? coordinator.CheckKnownAsync(session, identity, cancellationToken, settlement,
                evidence => MatchesResult(submission, evidence) && HasExactFingerprint(identity, submission))
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.Incompatible));

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, PendingOperation identity,
        RecoveryCheck reviewed, CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null) =>
        Includes(identity) && reviewed.Certification?.Identity == identity
            ? coordinator.ConfirmKnownNotExecutedAsync(session, reviewed, new SalesAdmission(api, confirming: true), cancellationToken, settlement)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private static bool Includes(PendingOperation pending) =>
        pending.Protocol == "web5-resolution-v1" && pending.RequiresSalesSnapshot;

    private static bool MatchesResult(SalesSubmission submission, OperationEvidence evidence) =>
        evidence.Sale is { } sale && sale.SaleId == evidence.ResultId && submission.MatchesResult(sale);

    private bool HasExactFingerprint(PendingOperation identity, SalesSubmission submission)
    {
        try
        {
            return api.FingerprintSalesWrite(submission) == identity.Fingerprint;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static SalesWriteResult Rejected(string code) =>
        new(new(RecoveryStatus.AdmissionRejected), [new(null, null, code)]);
}
