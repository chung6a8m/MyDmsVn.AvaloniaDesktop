using System.Text;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Products;

public sealed class ProductCatalog(IProductWriteApi api, WriteRecoveryCoordinator coordinator) : IProductCatalog
{
    private const string Protocol = "master-write-v1";
    private const string Conflict = "Catalog.ConcurrencyConflict";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool IsProductOperation(PendingOperation pending) => pending.Protocol == Protocol && IsProductKind(pending.Kind);

    public async Task<ProductWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CancellationToken cancellationToken)
    {
        var context = await api.ReadProductWriteContextAsync(session, cancellationToken).ConfigureAwait(false);
        return new(Evaluate(session, context, ProductWriteAction.Create), Evaluate(session, context, ProductWriteAction.Update),
            Evaluate(session, context, ProductWriteAction.SetActive));
    }

    public async Task<ProductWriteResult> SubmitAsync(SessionSnapshot session, ProductEdit edit, CancellationToken cancellationToken,
        WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null)
    {
        var errors = Validate(edit);
        if (errors.Count != 0)
            return new(new(RecoveryStatus.AdmissionRejected), errors);

        ProductWriteContext context;
        try
        {
            context = await api.ReadProductWriteContextAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (ClientApiException error)
        {
            return Rejected(error.Code ?? error.Failure.ToString());
        }

        var assessment = Evaluate(session, context, edit.Action);
        if (assessment != WriteCapabilityAssessment.Supported)
            return Rejected(assessment.ToString());
        var intent = api.PrepareProductWrite(session, context.Operation!.DeploymentEpoch, edit);
        var admission = new ProductAdmission(api);
        var outcome = await coordinator.SubmitAsync(session, intent, admission, cancellationToken, reservation, settlement).ConfigureAwait(false);
        if (outcome.Status == RecoveryStatus.AdmissionRejected)
        {
            if (admission.ErrorCode is { } admissionError)
                return Rejected(admissionError);
            if (admission.Current is { } compared && compared.RowVersion != edit.Original?.RowVersion)
                return Rejected(Conflict, compared);
        }

        // An application error describes the submitted snapshot. Settlement still requires protected exact readback.
        var submittedErrors = MapSubmittedErrors(outcome.SubmissionError, edit.Action);
        if (outcome is { Status: RecoveryStatus.PendingUnknown, SubmissionError.Code: Conflict })
        {
            var exact = await coordinator.CheckMatchingAsync(session, pending => pending == intent.Identity, cancellationToken, settlement)
                .ConfigureAwait(false);
            if (exact.Status is RecoveryStatus.Committed or RecoveryStatus.CertifiedNotExecuted)
                outcome = exact;
        }
        return new(outcome, submittedErrors);
    }

    public async Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null)
    {
        var current = await coordinator.CheckMatchingAsync(session, IsProductOperation, cancellationToken, settlement)
            .ConfigureAwait(false);
        if (current.Status != RecoveryStatus.Clear || settlement is null)
            return current;

        // The live journal takes priority over any previous settlement awaiting delivery.
        return await coordinator.ReadSettledAsync(session, settlement, IsProductOperation,
            new ProductAdmission(api), cancellationToken).ConfigureAwait(false) ?? current;
    }

    public Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null) =>
        reviewed.Certification is { } certificate && IsProductOperation(certificate.Identity)
            ? coordinator.ConfirmNotExecutedAsync(session, reviewed, new ProductAdmission(api), cancellationToken, settlement)
            : Task.FromResult(new RecoveryCheck(RecoveryStatus.PendingUnknown));

    private static bool IsProductKind(string? kind) =>
        kind is "Catalog.products.Create" or "Catalog.products.Update" or "Catalog.products.SetActive";

    private static WriteCapabilityAssessment Evaluate(SessionSnapshot session, ProductWriteContext context, ProductWriteAction action) =>
        WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, $"Catalog.products.{action}",
            session.Identity.UserId, context.Operation, session.Capabilities, context.CanRead && context.CanWrite,
            requireCatalogConcurrency: true);

    private static ProductWriteResult Rejected(string code, Product? current = null) =>
        new(new(RecoveryStatus.AdmissionRejected), [new(null, code)], current);

    private static IReadOnlyList<ProductFieldError> Validate(ProductEdit edit)
    {
        List<ProductFieldError> errors = [];
        if (!Enum.IsDefined(edit.Action)
            || (edit.Action == ProductWriteAction.Create) != (edit.Original is null))
            return [new(null, "Catalog.InvalidIntent")];
        if (edit.Action == ProductWriteAction.Create && !edit.IsActive)
            errors.Add(new("isActive", "Catalog.CreateRequiresActive"));
        if (edit.Original is { } original && (original.Id <= 0 || !WriteIntent.IsRowVersion(original.RowVersion)))
            errors.Add(new(null, "Catalog.InvalidRowVersion"));
        if (edit.Action is ProductWriteAction.Create or ProductWriteAction.Update)
        {
            ValidateText("code", edit.Code, 32);
            ValidateText("name", edit.Name, 256);
            ValidateText("unit", edit.Unit, 32);
        }
        return errors.AsReadOnly();

        void ValidateText(string field, string? value, int limit)
        {
            if (value is null || value.All(c => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r' or '\u00a0'))
                errors.Add(new(field, "Validation.Required"));
            else if (value.Length > limit)
                errors.Add(new(field, "Validation.MaximumLength"));
            else if (value.Contains('\0') || !IsValidUnicode(value))
                errors.Add(new(field, "Validation.InvalidCharacter"));
        }
    }

    private static bool IsValidUnicode(string value)
    {
        try
        {
            _ = StrictUtf8.GetByteCount(value);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static IReadOnlyList<ProductFieldError> MapSubmittedErrors(ClientApiError? error, ProductWriteAction action)
    {
        if (error is null)
            return [];
        if (error.Code == "Auth.Forbidden")
            return [new(null, nameof(WriteCapabilityAssessment.MissingPermission))];
        var details = error.Details
            .Where(detail => detail.Code.Length is > 0 and <= 128 &&
                detail.Code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            .Select(detail =>
            {
                var field = detail.Field;
                if (field is not null && field.StartsWith("request.", StringComparison.Ordinal))
                    field = field["request.".Length..];
                var recognized = action == ProductWriteAction.SetActive
                    ? field == "isActive" : field is "code" or "name" or "unit";
                return new ProductFieldError(recognized ? field : null, detail.Code);
            })
            .Distinct().ToArray();
        return details.Length == 0 ? [new(null, error.Code)] : Array.AsReadOnly(details);
    }

    private sealed class ProductAdmission(IProductWriteApi api) : IWriteAdmission
    {
        public Product? Current { get; private set; }
        public string? ErrorCode { get; private set; }

        public async Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Current = null;
            ErrorCode = null;
            if (!IsProductOperation(pending))
                return null;
            try
            {
                var baseline = await api.ReadProductWriteBaselineAsync(session, (int?)pending.TargetId, cancellationToken)
                    .ConfigureAwait(false);
                if (!baseline.IsAuthorized)
                {
                    ErrorCode = nameof(WriteCapabilityAssessment.MissingPermission);
                    return null;
                }
                if (pending.TargetId.HasValue && baseline.Current?.Id != pending.TargetId)
                {
                    ErrorCode = "Product.NotFound";
                    return null;
                }
                if (pending.TargetId.HasValue && !WriteIntent.IsRowVersion(baseline.Current?.RowVersion))
                {
                    ErrorCode = "Catalog.InvalidRowVersion";
                    return null;
                }
                Current = baseline.Current;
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
