using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Products;

public enum ProductWriteAction { Create, Update, SetActive }

public sealed record ProductEdit(ProductWriteAction Action, Product? Original, string Code, string Name, string Unit, bool IsActive);

public sealed record ProductFieldError(string? Field, string Code);

public sealed record ProductWriteAvailability(WriteCapabilityAssessment Create, WriteCapabilityAssessment Update,
    WriteCapabilityAssessment SetActive);

public sealed record ProductWriteResult(RecoveryCheck Recovery, IReadOnlyList<ProductFieldError> Errors, Product? Current = null);

public interface IProductCatalog
{
    Task<ProductWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<ProductWriteResult> SubmitAsync(SessionSnapshot session, ProductEdit edit, CancellationToken cancellationToken,
        WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null);
    Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null);
    Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, RecoveryCheck reviewed, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null);
}

public sealed record ProductWriteContext(OperationCapabilityContext? Operation, bool CanRead, bool CanWrite);
public sealed record ProductWriteBaseline(bool IsAuthorized, Product? Current);

public interface IProductWriteApi
{
    Task<ProductWriteContext> ReadProductWriteContextAsync(SessionSnapshot session, CancellationToken cancellationToken);
    Task<ProductWriteBaseline> ReadProductWriteBaselineAsync(SessionSnapshot session, int? productId, CancellationToken cancellationToken);
    WriteIntent PrepareProductWrite(SessionSnapshot session, Guid deploymentEpoch, ProductEdit edit);
}
