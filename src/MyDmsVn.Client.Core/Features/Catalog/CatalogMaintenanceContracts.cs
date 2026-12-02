using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Catalog;

public enum CatalogWriteAction { Create, Update, SetActive }

public abstract record CatalogEdit
{
    private protected CatalogEdit(CatalogWriteAction action, string code, string name, bool isActive)
    {
        Action = action;
        Code = code;
        Name = name;
        IsActive = isActive;
    }

    public CatalogWriteAction Action { get; init; }
    public string Code { get; init; }
    public string Name { get; init; }
    public bool IsActive { get; init; }
    public abstract CatalogKind Kind { get; }
    public abstract IManagedCatalogRow? Original { get; }
}

public sealed record CustomerEdit(CatalogWriteAction Action, Customer? Baseline, string Code, string Name,
    string? Address, string? Phone, string? TaxCode, bool IsActive) : CatalogEdit(Action, Code, Name, IsActive)
{
    public override CatalogKind Kind => CatalogKind.Customers;
    public override Customer? Original => Baseline;
}

public sealed record WarehouseEdit(CatalogWriteAction Action, Warehouse? Baseline, string Code, string Name,
    string? Address, bool IsActive) : CatalogEdit(Action, Code, Name, IsActive)
{
    public override CatalogKind Kind => CatalogKind.Warehouses;
    public override Warehouse? Original => Baseline;
}

public sealed record EmployeeEdit(CatalogWriteAction Action, Employee? Baseline, string Code, string Name,
    string? Phone, int? UserId, bool IsActive) : CatalogEdit(Action, Code, Name, IsActive)
{
    public override CatalogKind Kind => CatalogKind.Employees;
    public override Employee? Original => Baseline;
}

public sealed record CatalogFieldError(string? Field, string Code);

public sealed record CatalogWriteAvailability(WriteCapabilityAssessment Create, WriteCapabilityAssessment Update,
    WriteCapabilityAssessment SetActive);

public sealed record CatalogWriteResult(RecoveryCheck Recovery, IReadOnlyList<CatalogFieldError> Errors, IManagedCatalogRow? Current = null);

public interface ICatalogMaintenance
{
    Task<CatalogWriteAvailability> GetWriteAvailabilityAsync(SessionSnapshot session, CatalogKind kind, CancellationToken cancellationToken);
    Task<CatalogWriteResult> SubmitAsync(SessionSnapshot session, CatalogEdit edit, CancellationToken cancellationToken,
        WriteReservation? reservation = null, WriteSettlementHandoff? settlement = null);
    Task<RecoveryCheck> CheckAsync(SessionSnapshot session, CatalogKind kind, CancellationToken cancellationToken,
        WriteSettlementHandoff? settlement = null);
    Task<RecoveryCheck> ConfirmNotExecutedAsync(SessionSnapshot session, CatalogKind kind, RecoveryCheck reviewed,
        CancellationToken cancellationToken, WriteSettlementHandoff? settlement = null);
}

public sealed record CatalogWriteContext(OperationCapabilityContext? Operation, bool CanRead, bool CanWrite);
public sealed record CatalogWriteBaseline(bool IsAuthorized, IManagedCatalogRow? Current);

public interface ICatalogWriteApi
{
    Task<CatalogWriteContext> ReadWriteContextAsync(SessionSnapshot session, CatalogKind kind, CancellationToken cancellationToken);
    Task<CatalogWriteBaseline> ReadWriteBaselineAsync(SessionSnapshot session, CatalogKind kind, int? id, CancellationToken cancellationToken);
    WriteIntent PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, CatalogEdit edit);
}
