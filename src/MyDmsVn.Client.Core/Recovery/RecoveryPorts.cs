using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Recovery;

public interface IPendingOperationStore
{
    // Reservation is atomic and durable before it returns true. Settlement compares the whole record.
    Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken);
    Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken);
    // Invoke the guard on the storage worker with the commit action after preparing the
    // exact delete. A declined guard must leave the transaction uncommitted.
    Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
        CancellationToken cancellationToken);
}

internal interface IPairedWritePersistence
{
    Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken);
    Task<bool> TrySettleAsync(OperationEvidence evidence, Func<Action, bool> commitIfAuthorized,
        CancellationToken cancellationToken);
}

public sealed record RecoveryCertificate(string DecisionId, string CaseId, string DecidedAtUtc,
    string? RejectionCode = null)
{
    public bool MatchesRejection(PendingOperation pending)
    {
        bool master = pending.Protocol == "master-write-v1";
        bool versionedSecurity = master && pending.TargetId is > 0 and <= int.MaxValue
            && SecurityOperations.Scope(pending.Kind) is { Target: true } scope
            && (pending.Method, pending.RouteScope) == (scope.Method, scope.Route);
        string securityCase = $"security-conflict-{pending.OperationId:D}";
        return RejectionCode switch
        {
            null => !versionedSecurity || CaseId != securityCase,
            "Catalog.ConcurrencyConflict" => master && pending.TargetId.HasValue
                && pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal)
                && CaseId == $"rv-conflict-{pending.OperationId:D}",
            "Security.RevisionConflict" => versionedSecurity && CaseId == securityCase,
            _ => false
        };
    }
}

public enum OperationOutcomeState { Unknown, Committed, CertifiedNotExecuted }

public sealed record SalesPostReceipt(long SaleId, DateTimeOffset PostedAtUtc, string Version);

public sealed record GoodsReceiptPostResult(long ReceiptId, DateTimeOffset PostedAtUtc);

public sealed record OperationEvidence(PendingOperation Identity, OperationOutcomeState State,
    long? ResultId = null, RecoveryCertificate? Certificate = null)
{
    public SaleDetail? Sale { get; init; }
    public SalesPostReceipt? SalesPost { get; init; }
    public ReceiptDetail? Receipt { get; init; }
    public GoodsReceiptPostResult? ReceiptPost { get; init; }
    public SecurityWriteResult? Security { get; init; }
}

public interface IOperationRecoveryApi
{
    // The adapter verifies protocol, current authorization and the complete wire result.
    Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
        CancellationToken cancellationToken);
}

public interface IOperationMutationApi
{
    // Caller has reserved pending durably. There is no retry, redirect or refresh replay here.
    Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
        ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken cancellationToken);
}

public interface IOperationAdmissionPolicy
{
    // Return the exact admitted session snapshot, including any read-only refresh.
    Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
        CancellationToken cancellationToken);
}

public sealed record WriteAdmission(string? CurrentVersion, bool MasterFeatureWriteGranted = false);

public interface IWriteAdmission
{
    // Feature use case must fetch current feature write permission and the
    // authorized target baseline. Returning null means admission is unavailable or rejected.
    Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
        CancellationToken cancellationToken);
}
