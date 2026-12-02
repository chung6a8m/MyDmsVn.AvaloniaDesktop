using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class CatalogMaintenanceTests
{
    private const string OriginalVersion = "AQIDBAUGBwg=";
    private const string LaterVersion = "CAcGBQQDAgE=";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(CatalogKind.Customers, "address")]
    [InlineData(CatalogKind.Warehouses, "address")]
    [InlineData(CatalogKind.Employees, "userId")]
    public async Task EntityValidationRunsBeforeCapabilityOrTransport(CatalogKind kind, string field)
    {
        var rig = new Rig(kind);
        CatalogEdit edit = rig.Update switch
        {
            CustomerEdit customer => customer with { Address = new string('a', 501) },
            WarehouseEdit warehouse => warehouse with { Address = new string('a', 501) },
            EmployeeEdit employee => employee with { UserId = 0 },
            _ => throw new InvalidOperationException()
        };

        var result = await rig.Send(edit);
        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Recovery.Status);
        Assert.Equal(field, Assert.Single(result.Errors).Field);
        Assert.Equal(0, rig.ContextReads);
        Assert.Equal(0, rig.Dispatches);
    }

    [Theory]
    [InlineData(CatalogKind.Customers)]
    [InlineData(CatalogKind.Warehouses)]
    [InlineData(CatalogKind.Employees)]
    public async Task PermissionRevokedDuringSubmissionAndStaleVersionBothPreventDispatch(CatalogKind kind)
    {
        var rig = new Rig(kind) { BaselineAuthorized = false };
        Assert.Equal("MissingPermission", Assert.Single((await rig.Send()).Errors).Code);

        rig.BaselineAuthorized = true;
        rig.Baseline = Row(kind, version: LaterVersion);
        var stale = await rig.Send();
        Assert.Equal("Catalog.ConcurrencyConflict", Assert.Single(stale.Errors).Code);
        Assert.Equal(LaterVersion, stale.Current?.RowVersion);
        Assert.Equal(OriginalVersion, rig.Update.Original!.RowVersion);
        Assert.Equal(0, rig.Dispatches);
        Assert.Null(rig.Stored);
    }

    [Theory]
    [InlineData(CatalogKind.Customers, CatalogKind.Employees)]
    [InlineData(CatalogKind.Warehouses, CatalogKind.Customers)]
    [InlineData(CatalogKind.Employees, CatalogKind.Warehouses)]
    public async Task LostAckUsesSharedFenceAndOnlyMatchingFeatureMayCheckOutcome(CatalogKind kind, CatalogKind other)
    {
        var rig = new Rig(kind);
        var attempted = await rig.Send();
        Assert.Equal(RecoveryStatus.PendingUnknown, attempted.Recovery.Status);
        var pending = Assert.IsType<PendingOperation>(rig.Stored);
        Assert.Equal(pending.OperationId, attempted.Recovery.OperationId);

        var otherRig = new Rig(other) { Stored = pending };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await otherRig.Send()).Recovery.Status);
        Assert.Equal(0, otherRig.Dispatches);
        Assert.Equal(RecoveryStatus.OutsideFeature, (await rig.Check(other)).Status);
        Assert.Equal(0, rig.OutcomeReads);

        rig.Evidence = new(pending with { Fingerprint = new string('b', 64) }, OperationOutcomeState.Committed, 12);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Check(kind)).Status);
        Assert.Equal(pending, rig.Stored);

        rig.Evidence = new(pending, OperationOutcomeState.Committed, 12);
        Assert.Equal(RecoveryStatus.Committed, (await rig.Check(kind)).Status);
        Assert.Equal(1, rig.Dispatches);
        Assert.Null(rig.Stored);
    }

    [Theory]
    [InlineData(CatalogKind.Customers, "Customer.DuplicateCode", "Code", "code")]
    [InlineData(CatalogKind.Warehouses, "Validation.MaximumLength", "Request.Address", "address")]
    [InlineData(CatalogKind.Employees, "Employee.UserNotFound", null, "userId")]
    [InlineData(CatalogKind.Employees, "Validation.MaximumLength", "Request.Address", null)]
    public async Task SubmittedErrorsUseOnlyFieldsFromTheSubmittedEntity(CatalogKind kind, string code, string? field, string? expectedField)
    {
        var rig = new Rig(kind)
        {
            DispatchError = new ClientApiException(ApiFailure.Application, httpStatus: 409,
                error: new ClientApiError(code, "server detail", [new(code, "detail", field)], null))
        };
        var result = await rig.Send();
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.Equal(new CatalogFieldError(expectedField, code), Assert.Single(result.Errors));
        Assert.NotNull(rig.Stored);
    }

    [Theory]
    [InlineData(CatalogKind.Customers, CatalogKind.Employees)]
    [InlineData(CatalogKind.Warehouses, CatalogKind.Customers)]
    [InlineData(CatalogKind.Employees, CatalogKind.Warehouses)]
    public async Task CertifiedStaleConflictNeedsMatchingFeatureAndFreshAuthorizedBaseline(CatalogKind kind, CatalogKind other)
    {
        var rig = new Rig(kind) { CertifyConflict = true };
        var result = await rig.Send();
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, result.Recovery.Status);
        Assert.Equal("Catalog.ConcurrencyConflict", Assert.Single(result.Errors).Code);
        Assert.NotNull(rig.Stored);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Confirm(other, result.Recovery)).Status);

        rig.BaselineAuthorized = false;
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Confirm(kind, result.Recovery)).Status);
        Assert.NotNull(rig.Stored);

        rig.BaselineAuthorized = true;
        rig.Baseline = Row(kind, version: LaterVersion);
        Assert.Equal(RecoveryStatus.ClearedForNewIntent, (await rig.Confirm(kind, result.Recovery)).Status);
        Assert.Null(rig.Stored);
        Assert.Equal(1, rig.Dispatches);
    }

    private static IManagedCatalogRow Row(CatalogKind kind, string version = OriginalVersion, bool active = true) => kind switch
    {
        CatalogKind.Customers => new Customer(12, "C", "Customer", active, null, null, null, version),
        CatalogKind.Warehouses => new Warehouse(12, "W", "Warehouse", active, null, version),
        CatalogKind.Employees => new Employee(12, "E", "Employee", active, null, null, version),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    [Theory]
    [InlineData(CatalogKind.Customers, "Customer.NotFound")]
    [InlineData(CatalogKind.Warehouses, "Warehouse.NotFound")]
    [InlineData(CatalogKind.Employees, "Employee.NotFound")]
    public async Task SavedLookupRetainsIdAcrossInactiveMissingAndUnauthorized(CatalogKind kind, string missingCode)
    {
        var rig = new Rig(kind) { Baseline = Row(kind, active: false) };
        var lookup = new SavedCatalogLookup(rig, rig);
        var inactive = await lookup.ResolveAsync(rig.Current, kind, 12, Token);
        Assert.Equal(new(kind, 12, SavedCatalogStatus.Inactive, rig.Baseline!.Code, rig.Baseline.Name), inactive);

        rig.DetailError = new(ApiFailure.Application, missingCode, 404);
        Assert.Equal(new(kind, 12, SavedCatalogStatus.Missing), await lookup.ResolveAsync(rig.Current, kind, 12, Token));

        rig.DetailError = new(ApiFailure.Forbidden, "Auth.Forbidden", 403);
        Assert.Equal(new(kind, 12, SavedCatalogStatus.Unavailable), await lookup.ResolveAsync(rig.Current, kind, 12, Token));
    }

    [Fact]
    public async Task SavedLookupRejectsReplacementIdentityAndRetiredSession()
    {
        var rig = new Rig(CatalogKind.Customers)
        {
            Baseline = new Customer(13, "C", "Customer", true, null, null, null, OriginalVersion)
        };
        var lookup = new SavedCatalogLookup(rig, rig);
        var session = rig.Current;
        Assert.Equal(new(CatalogKind.Customers, 12, SavedCatalogStatus.Unavailable),
            await lookup.ResolveAsync(session, CatalogKind.Customers, 12, Token));

        rig.Baseline = Row(CatalogKind.Customers);
        rig.SwitchActorOnDetail = true;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            lookup.ResolveAsync(session, CatalogKind.Customers, 12, Token));
    }

    private sealed class Rig : ICatalogWriteApi, IManagedCatalogDetailReader, ISessionClient, IPendingOperationStore,
        IOperationRecoveryApi, IOperationMutationApi, IOperationAdmissionPolicy
    {
        private const string Protocol = "master-write-v1";
        private readonly CatalogMaintenance _catalog;
        private readonly CatalogKind _kind;
        private readonly Guid _epoch = Guid.NewGuid();

        public Rig(CatalogKind kind)
        {
            _kind = kind;
            Baseline = Row(kind);
            Update = Baseline switch
            {
                Customer current => new CustomerEdit(CatalogWriteAction.Update, current, "C", "Customer", null, null, null, true),
                Warehouse current => new WarehouseEdit(CatalogWriteAction.Update, current, "W", "Warehouse", null, true),
                Employee current => new EmployeeEdit(CatalogWriteAction.Update, current, "E", "Employee", null, null, true),
                _ => throw new InvalidOperationException()
            };
            _catalog = new(this, new(this, this, this, this, this));
        }

        public CatalogEdit Update { get; }
        public IManagedCatalogRow? Baseline { get; set; }
        public bool BaselineAuthorized { get; set; } = true;
        public bool CertifyConflict { get; init; }
        public bool SwitchActorOnDetail { get; set; }
        public ClientApiException? DispatchError { get; init; }
        public ClientApiException? DetailError { get; set; }
        public PendingOperation? Stored { get; set; }
        public OperationEvidence? Evidence { get; set; }
        public int ContextReads { get; private set; }
        public int Dispatches { get; private set; }
        public int OutcomeReads { get; private set; }
        public SessionSnapshot Current { get; private set; } = new(1,
            ConnectionProfile.Create("profile", "https://example.test"), new(7, "actor", "Actor"),
            new Dictionary<string, SessionCapabilities>());

        public Task<CatalogWriteResult> Send(CatalogEdit? edit = null) => _catalog.SubmitAsync(Current, edit ?? Update, Token);
        public Task<RecoveryCheck> Check(CatalogKind kind) => _catalog.CheckAsync(Current, kind, Token);
        public Task<RecoveryCheck> Confirm(CatalogKind kind, RecoveryCheck reviewed) =>
            _catalog.ConfirmNotExecutedAsync(Current, kind, reviewed, Token);

        public Task<Customer> GetCustomerAsync(int id, CancellationToken token) => ReadDetailAsync<Customer>(id);
        public Task<Warehouse> GetWarehouseAsync(int id, CancellationToken token) => ReadDetailAsync<Warehouse>(id);
        public Task<Employee> GetEmployeeAsync(int id, CancellationToken token) => ReadDetailAsync<Employee>(id);

        private Task<TRow> ReadDetailAsync<TRow>(int id) where TRow : IManagedCatalogRow
        {
            Assert.Equal(12, id);
            if (SwitchActorOnDetail)
                Current = Current with { Generation = 2, Identity = new(8, "other", "Other") };
            if (DetailError is not null)
                return Task.FromException<TRow>(DetailError);
            return Task.FromResult((TRow)Baseline!);
        }

        public Task<CatalogWriteContext> ReadWriteContextAsync(SessionSnapshot session, CatalogKind kind, CancellationToken token)
        {
            Assert.Equal(_kind, kind);
            ContextReads++;
            return Task.FromResult(new CatalogWriteContext(new(Protocol, _epoch, Current.Identity.UserId,
                Enum.GetValues<CatalogWriteAction>().Select(action => CatalogOperations.Kind(kind, action)).ToHashSet(),
                "catalog-rowversion-v1"), true, true));
        }

        public Task<CatalogWriteBaseline> ReadWriteBaselineAsync(SessionSnapshot session, CatalogKind kind,
            int? id, CancellationToken token)
        {
            Assert.Equal(_kind, kind);
            return Task.FromResult(new CatalogWriteBaseline(BaselineAuthorized, Baseline));
        }

        public WriteIntent PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, CatalogEdit edit)
        {
            var kind = CatalogOperations.Kind(edit.Kind, edit.Action);
            var segment = CatalogOperations.PathSegment(edit.Kind);
            return new("https://example.test", Protocol, deploymentEpoch, Current.Identity.UserId, new string('a', 64),
                kind, "PUT", $"/api/v1/catalog/{segment}/{{id}}", edit.Original?.Id, "{}"u8, edit.Original?.RowVersion);
        }

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken token)
        {
            Assert.Equal(pending, Stored);
            Assert.Equal(OriginalVersion, originalRowVersion);
            Dispatches++;
            if (CertifyConflict)
            {
                Evidence = new(pending, OperationOutcomeState.CertifiedNotExecuted, Certificate:
                    new(Guid.NewGuid().ToString("D"), $"rv-conflict-{pending.OperationId:D}", "2026-12-02T01:00:00.0000000Z",
                        "Catalog.ConcurrencyConflict"));
                throw new ClientApiException(ApiFailure.Application, httpStatus: 409,
                    error: new("Catalog.ConcurrencyConflict", "conflict", [], null));
            }
            if (DispatchError is not null) throw DispatchError;
            return Task.FromResult<OperationEvidence?>(null);
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending, CancellationToken token)
        {
            OutcomeReads++;
            return Task.FromResult(Evidence);
        }

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending,
            bool masterFeatureWriteGranted, CancellationToken token) => Task.FromResult(masterFeatureWriteGranted ? Current : null);

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken token) => Task.FromResult(Stored);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken token)
        {
            if (Stored is not null) return Task.FromResult(false);
            Stored = pending;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized, CancellationToken token) =>
            Task.FromResult(Stored == expected && commitIfAuthorized(() => Stored = null));

        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (Current != expected) return false;
            commit();
            return true;
        }

        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password, CancellationToken token) =>
            throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken token) => throw new NotSupportedException();
    }
}
