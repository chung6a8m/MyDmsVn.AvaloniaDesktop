using System.Net;
using System.Text.Json;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using Xunit;

namespace MyDmsVn.Client.Api.Tests;

public sealed class CatalogMaintenanceTransportTests
{
    private const string Origin = "https://catalog.example";
    private const string Version = "AAAAAAAAAAE=";
    private const string ChangedVersion = "AAAAAAAAAAI=";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Expected hashes were calculated independently from the pinned MasterWriteProtocol
    // and CatalogRowVersion field ordering and tags.
    [Theory]
    [InlineData(CatalogKind.Customers, CatalogWriteAction.Create, "d98dbc4f70d3191264839896672e95a34ded90d4e144a4f7b12b447acf80ba0e",
        """{"code":"  C01  ","name":"Cà phê","address":null,"phone":"","taxCode":"VAT"}""")]
    [InlineData(CatalogKind.Customers, CatalogWriteAction.Update, "3239aa85d2b35f696cf5434f8adce7a5c83952848c049919557babcde4e21f44",
        """{"code":"C01","name":"New customer","address":"Hà Nội","phone":"","taxCode":null}""")]
    [InlineData(CatalogKind.Customers, CatalogWriteAction.SetActive, "015a98d31a3462ca2795619bbdaec6b849c794a90e7d156ea860967e495c4ae1",
        """{"isActive":false}""")]
    [InlineData(CatalogKind.Warehouses, CatalogWriteAction.Create, "2def090b3908abe15fad6e1196bed183a6d6c877ac6455c55e97d0d22c62894c",
        """{"code":"  W01  ","name":"Cà phê","address":null}""")]
    [InlineData(CatalogKind.Warehouses, CatalogWriteAction.Update, "97f1748f05f8463466616c7dd7dbc6aea5d1426e85fce2ca635f2644693aca97",
        """{"code":"W01","name":"New warehouse","address":"Hà Nội"}""")]
    [InlineData(CatalogKind.Warehouses, CatalogWriteAction.SetActive, "2c1497b589d23690c2b2d8c20368f58147d3be55de168032b61615e37a912f55",
        """{"isActive":false}""")]
    [InlineData(CatalogKind.Employees, CatalogWriteAction.Create, "dbd7c65feca10e0ce4a92f8707daf1c02b86c6d7a2a83b3ac069a1330702bec8",
        """{"code":"  E01  ","name":"Cà phê","phone":null,"userId":17}""")]
    [InlineData(CatalogKind.Employees, CatalogWriteAction.Update, "c4b46fc17ff9fabe5540dfaa1445d2b7e5e17e0b285df3a305c1d66c59e8f88f",
        """{"code":"E01","name":"New employee","phone":"0123","userId":null}""")]
    [InlineData(CatalogKind.Employees, CatalogWriteAction.SetActive, "f9c3d59b979d959308daa730fc35ac5b843d025a692e420cba9470f543795bc4",
        """{"isActive":false}""")]
    public async Task Catalog_write_dispatches_once_with_the_persisted_contract_identity(CatalogKind kind,
        CatalogWriteAction action, string expectedFingerprint, string expectedBody)
    {
        using var fixture = new Fixture(kind);
        var session = await fixture.LoginAsync();
        var (method, suffix) = action switch
        {
            CatalogWriteAction.Create => ("POST", ""),
            CatalogWriteAction.Update => ("PUT", "/3"),
            CatalogWriteAction.SetActive => ("PUT", "/3/active"),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        bool isCreate = action == CatalogWriteAction.Create;
        fixture.OnWrite = async request =>
        {
            var pending = Assert.IsType<PendingOperation>(fixture.Pending);
            Assert.Equal(method, request.Method.Method);
            Assert.Equal(fixture.Path + suffix, request.RequestUri!.AbsolutePath);
            Assert.Equal(expectedFingerprint, pending.Fingerprint);
            Assert.Equal(expectedFingerprint, Header(request, "X-MyDmsVn-Operation-Fingerprint"));
            Assert.Equal(pending.OperationId.ToString("D"), Header(request, "Idempotency-Key"));
            Assert.Equal(pending.DeploymentEpoch.ToString("D"), Header(request, "X-MyDmsVn-Deployment-Epoch"));
            Assert.Equal("master-write-v1", Header(request, "X-MyDmsVn-Master-Write"));
            Assert.Equal(isCreate ? null : Version, Header(request, "X-MyDmsVn-Catalog-RowVersion"));
            using var sent = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Token));
            using var expected = JsonDocument.Parse(expectedBody);
            Assert.True(JsonElement.DeepEquals(expected.RootElement, sent.RootElement), sent.RootElement.GetRawText());
            return SessionClientTests.Ok("{}");
        };

        var result = await fixture.Catalog.SubmitAsync(session, Edit(kind, action), Token);

        Assert.Equal(RecoveryStatus.Committed, result.Recovery.Status);
        Assert.Equal($"Catalog.{fixture.Family}.{action}", result.Recovery.Kind);
        Assert.Equal(3, result.Recovery.ResultId);
        Assert.Equal(1, fixture.Mutations);
        Assert.Equal(1, fixture.Resolutions);
        Assert.Null(fixture.Pending);
    }

    [Theory]
    [InlineData(CatalogKind.Customers)]
    [InlineData(CatalogKind.Warehouses)]
    [InlineData(CatalogKind.Employees)]
    public async Task Permission_stale_baseline_and_concurrency_recheck_deny_dispatch(CatalogKind kind)
    {
        using var fixture = new Fixture(kind);
        var session = await fixture.LoginAsync();
        fixture.WriteAllowed = false;
        var denied = await fixture.Catalog.SubmitAsync(session, Edit(kind, CatalogWriteAction.Update), Token);
        Assert.Equal("MissingPermission", Assert.Single(denied.Errors).Code);

        fixture.WriteAllowed = true;
        fixture.WrongPermissionSubject = true;
        var mismatched = await fixture.Catalog.SubmitAsync(session, Edit(kind, CatalogWriteAction.Update), Token);
        Assert.Equal(RecoveryStatus.AdmissionRejected, mismatched.Recovery.Status);
        fixture.WrongPermissionSubject = false;

        fixture.DetailVersion = ChangedVersion;
        var stale = await fixture.Catalog.SubmitAsync(session, Edit(kind, CatalogWriteAction.Update), Token);
        Assert.Equal("Catalog.ConcurrencyConflict", Assert.Single(stale.Errors).Code);
        Assert.Equal(ChangedVersion, stale.Current?.RowVersion);

        fixture.DetailVersion = Version;
        fixture.RevokeCatalogConcurrencyAfterNextContext();
        var unsupported = await fixture.Catalog.SubmitAsync(session, Edit(kind, CatalogWriteAction.Create), Token);
        Assert.Equal(RecoveryStatus.AdmissionRejected, unsupported.Recovery.Status);
        Assert.Equal(0, fixture.Mutations);
        Assert.Null(fixture.Pending);
    }

    [Theory]
    [InlineData(CatalogKind.Customers, CatalogKind.Employees)]
    [InlineData(CatalogKind.Warehouses, CatalogKind.Customers)]
    [InlineData(CatalogKind.Employees, CatalogKind.Warehouses)]
    public async Task Lost_ack_requires_exact_read_and_preserves_the_shared_write_fence(CatalogKind kind, CatalogKind other)
    {
        using var fixture = new Fixture(kind) { OnWrite = _ => throw new HttpRequestException("Lost response") };
        var session = await fixture.LoginAsync();

        var attempt = await fixture.Catalog.SubmitAsync(session, Edit(kind, CatalogWriteAction.Update), Token);
        Assert.Equal(RecoveryStatus.PendingUnknown, attempt.Recovery.Status);
        var pending = Assert.IsType<PendingOperation>(fixture.Pending);
        Assert.Equal(RecoveryStatus.OutsideFeature, (await fixture.Catalog.CheckAsync(session, other, Token)).Status);
        Assert.Equal(pending, fixture.Pending);
        Assert.Equal(0, fixture.Resolutions);
        Assert.Equal(RecoveryStatus.Committed, (await fixture.Catalog.CheckAsync(session, kind, Token)).Status);
        Assert.Equal(1, fixture.Mutations);
        Assert.Equal(1, fixture.Resolutions);
        Assert.Null(fixture.Pending);
    }

    [Theory]
    [InlineData(CatalogKind.Customers, "Customer.DuplicateCode", "code")]
    [InlineData(CatalogKind.Warehouses, "Warehouse.DuplicateCode", "code")]
    [InlineData(CatalogKind.Employees, "Employee.DuplicateCode", "code")]
    [InlineData(CatalogKind.Employees, "Employee.UserNotFound", "userId")]
    public async Task Entity_write_error_maps_to_submitted_field_and_keeps_pending(CatalogKind kind, string code, string field)
    {
        using var fixture = new Fixture(kind);
        fixture.OnWrite = _ => Task.FromResult(SessionClientTests.Json(JsonSerializer.Serialize(new
        {
            error = new { code, message = "Server rejection", details = Array.Empty<object>() }
        }), HttpStatusCode.Conflict));
        var session = await fixture.LoginAsync();
        var action = code == "Employee.UserNotFound" ? CatalogWriteAction.Create : CatalogWriteAction.Update;

        var result = await fixture.Catalog.SubmitAsync(session, Edit(kind, action), Token);

        var error = Assert.Single(result.Errors);
        Assert.Equal(code, error.Code);
        Assert.Equal(field, error.Field);
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.NotNull(fixture.Pending);
    }

    private static CatalogEdit Edit(CatalogKind kind, CatalogWriteAction action) => (kind, action) switch
    {
        (CatalogKind.Customers, CatalogWriteAction.Create) => new CustomerEdit(action, null, "  C01  ", "Cà phê", null, "", "VAT", true),
        (CatalogKind.Warehouses, CatalogWriteAction.Create) => new WarehouseEdit(action, null, "  W01  ", "Cà phê", null, true),
        (CatalogKind.Employees, CatalogWriteAction.Create) => new EmployeeEdit(action, null, "  E01  ", "Cà phê", null, 17, true),
        (CatalogKind.Customers, _) => new CustomerEdit(action,
            new Customer(3, "C01", "Old name", true, null, null, null, Version),
            "C01", "New customer", "Hà Nội", "", null, false),
        (CatalogKind.Warehouses, _) => new WarehouseEdit(action,
            new Warehouse(3, "W01", "Old name", true, null, Version),
            "W01", "New warehouse", "Hà Nội", false),
        (CatalogKind.Employees, _) => new EmployeeEdit(action,
            new Employee(3, "E01", "Old name", true, null, null, Version),
            "E01", "New employee", "0123", null, false),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? Assert.Single(values) : null;

    private sealed class Fixture : HttpMessageHandler, IPendingOperationStore
    {
        private readonly SessionClient _client;
        private readonly string _permissionBase;
        private int _contextReads;
        private int _lastContextWithConcurrency = int.MaxValue;
        internal CatalogMaintenance Catalog { get; }
        internal PendingOperation? Pending { get; private set; }
        internal int Mutations { get; private set; }
        internal int Resolutions { get; private set; }
        internal bool WriteAllowed { get; set; } = true;
        internal bool WrongPermissionSubject { get; set; }
        internal string DetailVersion { get; set; } = Version;
        internal Func<HttpRequestMessage, Task<HttpResponseMessage>>? OnWrite { get; set; }
        internal string Family { get; }
        internal string Path => $"/api/v1/catalog/{Family}";

        internal Fixture(CatalogKind kind)
        {
            (_permissionBase, Family) = kind switch
            {
                CatalogKind.Customers => ("Catalog.Customers.", "customers"),
                CatalogKind.Warehouses => ("Catalog.Warehouses.", "warehouses"),
                CatalogKind.Employees => ("Catalog.Employees.", "employees"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            _client = new SessionClient(_ => this);
            Catalog = new CatalogMaintenance(_client, new WriteRecoveryCoordinator(_client, this, _client, _client, _client));
        }

        internal Task<SessionSnapshot> LoginAsync() =>
            _client.LoginAsync(ConnectionProfile.Create("Catalog tests", Origin), "alice", "inert", Token);

        internal void RevokeCatalogConcurrencyAfterNextContext() => _lastContextWithConcurrency = _contextReads + 1;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.StartsWith("/api/v1/auth/", StringComparison.Ordinal))
                return Task.FromResult(SessionClientTests.Default(path + request.RequestUri.Query));
            if (request.Method != HttpMethod.Get)
            {
                Mutations++;
                return OnWrite?.Invoke(request) ?? Task.FromResult(SessionClientTests.Ok("{}"));
            }
            if (path == "/api/v1/security/permissions/check")
            {
                var query = request.RequestUri.Query;
                Assert.True(query == "?key=" + _permissionBase + "Read" || query == "?key=" + _permissionBase + "Write", query);
                return Ok(new
                {
                    permissionKey = WrongPermissionSubject ? "Catalog.Products.Read" : query["?key=".Length..],
                    isAllowed = query.EndsWith(".Read", StringComparison.Ordinal) || WriteAllowed
                });
            }
            if (path == "/api/v2/operations/context")
            {
                _contextReads++;
                Assert.Equal("master-write-v1", Header(request, "X-MyDmsVn-Master-Write"));
                return Ok(new
                {
                    contractVersion = "master-write-v1",
                    deploymentEpoch = "22222222-2222-4222-8222-222222222222",
                    actorUserId = 1,
                    supportedKinds = new[] { $"Catalog.{Family}.Create", $"Catalog.{Family}.Update", $"Catalog.{Family}.SetActive" },
                    certifiedNotExecuted = true,
                    catalogConcurrency = _contextReads <= _lastContextWithConcurrency ? "catalog-rowversion-v1" : null
                });
            }
            if (path == Path + "/3")
                return Ok(new { id = 3, code = "A", name = "Old name", isActive = true, rowVersion = DetailVersion });

            var pending = Assert.IsType<PendingOperation>(Pending);
            Assert.Equal($"/api/v2/operations/{pending.OperationId:D}/resolution", path);
            Assert.Equal(pending.Fingerprint, Header(request, "X-MyDmsVn-Operation-Fingerprint"));
            Resolutions++;
            return Ok(new
            {
                contractVersion = pending.Protocol, actorUserId = pending.ActorUserId, deploymentEpoch = pending.DeploymentEpoch,
                operationId = pending.OperationId, operationKind = pending.Kind, method = pending.Method, routeScope = pending.RouteScope,
                requestTargetId = pending.TargetId, requestFingerprint = pending.Fingerprint, state = "COMMITTED", resultId = 3
            });
        }

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) => Task.FromResult(Pending);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            if (Pending is not null)
                return Task.FromResult(false);
            Pending = pending;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken) => Task.FromResult(Pending == expected && commitIfAuthorized(() => Pending = null));

        private static Task<HttpResponseMessage> Ok<T>(T value) =>
            Task.FromResult(SessionClientTests.Ok(JsonSerializer.Serialize(value)));
    }
}
