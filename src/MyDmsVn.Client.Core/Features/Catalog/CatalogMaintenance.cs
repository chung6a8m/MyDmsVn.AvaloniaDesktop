using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Catalog;

public sealed class CatalogMaintenance(ICatalogWriteApi api, WriteRecoveryCoordinator coordinator) : ICatalogMaintenance
{
    private const string Conflict = "Catalog.ConcurrencyConflict";

    public async Task<CatalogWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CatalogKind kind,
        CancellationToken cancellationToken)
    {
        var context = await api.ReadWriteContextAsync(session, kind, cancellationToken).ConfigureAwait(false);
        return new(Evaluate(session, context, kind, CatalogWriteAction.Create), Evaluate(session, context, kind, CatalogWriteAction.Update),
            Evaluate(session, context, kind, CatalogWriteAction.SetActive));
    }

    public async Task<CatalogWriteResult> SubmitAsync(SessionSnapshot session, CatalogEdit edit, CancellationToken cancellationToken,
        WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null)
    {
        var errors = CatalogEditValidation.Validate(edit);
        if (errors.Count != 0)
            return new(new(RecoveryStatus.AdmissionRejected), errors);

        CatalogWriteContext context;
        try
        {
            context = await api.ReadWriteContextAsync(session, edit.Kind, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException error)
        {
            return Rejected(error.Code ?? error.Failure.ToString());
        }

        var assessment = Evaluate(session, context, edit.Kind, edit.Action);
        if (assessment != WriteCapabilityAssessment.Supported)
            return Rejected(assessment.ToString());
        var intent = api.PrepareWrite(session, context.Operation!.DeploymentEpoch, edit);
        var admission = new CatalogAdmission(api, edit.Kind);
        var outcome = await coordinator.SubmitAsync(session, intent, admission, cancellationToken, reservation, settlement).ConfigureAwait(false);
        if (outcome.Status == RecoveryStatus.AdmissionRejected)
        {
            if (admission.ErrorCode is { } admissionError)
                return Rejected(admissionError);
            if (admission.Current is { } compared && compared.RowVersion != edit.Original?.RowVersion)
                return Rejected(Conflict, compared);
        }

        // An application error describes the submitted snapshot. Settlement still requires protected exact readback.
        var submittedErrors = CatalogEditValidation.MapSubmittedErrors(edit, outcome.SubmissionError);
        if (outcome is { Status: RecoveryStatus.PendingUnknown, SubmissionError.Code: Conflict })
        {
            var exact = await coordinator.CheckMatchingAsync(session, pending => pending == intent.Identity, cancellationToken, settlement)
                .ConfigureAwait(false);
            if (exact.Status is RecoveryStatus.Committed or RecoveryStatus.CertifiedNotExecuted)
                outcome = exact;
        }
        return new(outcome, submittedErrors);
    }

    public async Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CatalogKind kind, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null)
    {
        bool Includes(PendingOperation pending) => CatalogOperations.Includes(kind, pending);
        var current = await coordinator.CheckMatchingAsync(session, Includes, cancellationToken, settlement)
            .ConfigureAwait(false);
        if (current.Status != RecoveryStatus.Clear || settlement is null)
            return current;

        // The live journal takes priority over any previous settlement awaiting delivery.
        return await coordinator.ReadSettledAsync(session, settlement, Includes,
            new CatalogAdmission(api, kind), cancellationToken).ConfigureAwait(false) ?? current;
    }

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, CatalogKind kind, RecoveryCheck reviewed, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null) =>
        reviewed.Certification is { } certificate && CatalogOperations.Includes(kind, certificate.Identity)
            ? coordinator.ConfirmNotExecutedAsync(session, reviewed, new CatalogAdmission(api, kind), cancellationToken, settlement)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private static WriteCapabilityAssessment Evaluate(SessionSnapshot session, CatalogWriteContext context, CatalogKind kind, CatalogWriteAction action) =>
        WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, CatalogOperations.Kind(kind, action),
            session.Identity.UserId, context.Operation, session.Capabilities, context.CanRead && context.CanWrite,
            requireCatalogConcurrency: true);

    private static CatalogWriteResult Rejected(string code, IManagedCatalogRow? current = null) =>
        new(new(RecoveryStatus.AdmissionRejected), [new(null, code)], current);

    private sealed class CatalogAdmission(ICatalogWriteApi api, CatalogKind kind) : IWriteAdmission
    {
        public IManagedCatalogRow? Current { get; private set; }
        public string? ErrorCode { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Current = null;
            ErrorCode = null;
            if (!CatalogOperations.Includes(kind, pending))
                return null;
            try
            {
                var baseline = await api.ReadWriteBaselineAsync(session, kind, (int?)pending.TargetId, cancellationToken)
                    .ConfigureAwait(false);
                if (!baseline.IsAuthorized)
                {
                    ErrorCode = nameof(WriteCapabilityAssessment.MissingPermission);
                    return null;
                }
                if (pending.TargetId.HasValue && (baseline.Current?.Id != pending.TargetId || baseline.Current.Kind != kind))
                {
                    ErrorCode = $"{CatalogOperations.EntityName(kind)}.NotFound";
                    return null;
                }
                if (pending.TargetId.HasValue && !WriteIntent.IsRowVersion(baseline.Current?.RowVersion))
                {
                    ErrorCode = "Catalog.InvalidRowVersion";
                    return null;
                }
                Current = pending.TargetId.HasValue ? baseline.Current : null;
                return new(Current?.RowVersion, MasterFeatureWriteGranted: true);
            }
            catch (ClientApiException error)
            {
                ErrorCode = error.Code ?? error.Failure.ToString();
                return null;
            }
        }
    }
}
