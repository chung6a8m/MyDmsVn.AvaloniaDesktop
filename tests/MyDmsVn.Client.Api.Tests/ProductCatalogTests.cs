using System.Net;
using System.Text.Json;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using Xunit;

namespace MyDmsVn.Client.Api.Tests;

public sealed class ProductCatalogTests
{
    private const string Origin = "https://catalog.example";
    private const string Version = "AAAAAAAAAAE=";
    private const string ChangedVersion = "AAAAAAAAAAI=";
    private const string ProductPath = "/api/v1/catalog/products";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly Product Original = new(3, "A", "Old name", true, "kg", Version);

    [Theory]
    [InlineData(ProductWriteAction.Create, "POST", ProductPath, "6fc9d47754ae9efe3fa324e230e31f73fb94ec2dd0a4840889713dba8bb65417")]
    [InlineData(ProductWriteAction.Update, "PUT", ProductPath + "/3", "8800366c740d0a7f1f34eee6f3e4de769231907d6970da3b5115b4118acd4b03")]
    [InlineData(ProductWriteAction.SetActive, "PUT", ProductPath + "/3/active", "dd18c05aef81d14c56d06202375ef9f125201ed936b941db124d658ad11b683d")]
    public async Task Product_write_persists_exact_wire_identity_before_sending(ProductWriteAction action,
        string method, string path, string independentlyCalculatedFingerprint)
    {
        using var fixture = new Fixture();
        var snapshot = await fixture.LoginAsync();
        var edit = action == ProductWriteAction.Create
            ? new ProductEdit(action, null, " A ", "Cà phê", "kg", true)
            : new ProductEdit(action, Original, "A", "B\nC", "kg", false);
        fixture.OnWrite = async request =>
        {
            var pending = Assert.IsType<PendingOperation>(fixture.Pending);
            Assert.Equal(method, request.Method.Method);
            Assert.Equal(path, request.RequestUri!.AbsolutePath);
            Assert.Equal(independentlyCalculatedFingerprint, pending.Fingerprint);
            Assert.Equal(independentlyCalculatedFingerprint, Header(request, "X-MyDmsVn-Operation-Fingerprint"));
            Assert.Equal(pending.OperationId.ToString("D"), Header(request, "Idempotency-Key"));
            Assert.Equal(pending.DeploymentEpoch.ToString("D"), Header(request, "X-MyDmsVn-Deployment-Epoch"));
            Assert.Equal("master-write-v1", Header(request, "X-MyDmsVn-Master-Write"));
            Assert.Equal(action == ProductWriteAction.Create ? null : Version, Header(request, "X-MyDmsVn-Catalog-RowVersion"));
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Token));
            var root = json.RootElement;
            if (action == ProductWriteAction.SetActive)
            {
                Assert.Equal("isActive", Assert.Single(root.EnumerateObject()).Name);
                Assert.False(root.GetProperty("isActive").GetBoolean());
                return SessionClientTests.Ok("{}");
            }
            Assert.Equal(new[] { "code", "name", "unit" }, root.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(edit.Code, root.GetProperty("code").GetString());
            Assert.Equal(edit.Name, root.GetProperty("name").GetString());
            Assert.Equal(edit.Unit, root.GetProperty("unit").GetString());
            return fixture.Detail();
        };

        var result = await fixture.Catalog.SubmitAsync(snapshot, edit, Token);

        Assert.Equal(RecoveryStatus.Committed, result.Recovery.Status);
        Assert.Equal($"Catalog.products.{action}", result.Recovery.Kind);
        Assert.Equal(3, result.Recovery.ResultId);
        Assert.Equal(1, fixture.Mutations);
        Assert.Equal(1, fixture.Resolutions);
        Assert.Null(fixture.Pending);
    }

    [Fact]
    public async Task Denied_or_unqualified_products_are_disabled_and_never_dispatched()
    {
        using var fixture = new Fixture();
        var snapshot = await fixture.LoginAsync();
        var availability = await fixture.Catalog.GetWriteAvailabilityAsync(snapshot, Token);
        Assert.Equal(WriteCapabilityAssessment.Supported, availability.Create);
        fixture.WriteAllowed = false;
        var denied = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);
        Assert.Equal("MissingPermission", Assert.Single(denied.Errors).Code);
        fixture.WriteAllowed = true;
        fixture.Subject = "Catalog.Other.Write";
        var mismatched = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);
        Assert.Equal(RecoveryStatus.AdmissionRejected, mismatched.Recovery.Status);
        fixture.Subject = null;
        fixture.Concurrency = null;
        availability = await fixture.Catalog.GetWriteAvailabilityAsync(snapshot, Token);
        Assert.Equal(WriteCapabilityAssessment.MissingCatalogConcurrency, availability.Create);
        Assert.Equal(WriteCapabilityAssessment.MissingCatalogConcurrency, availability.Update);
        fixture.Kinds = ["Catalog.products.SetActive"];
        Assert.Equal(WriteCapabilityAssessment.UnsupportedKind,
            (await fixture.Catalog.GetWriteAvailabilityAsync(snapshot, Token)).Create);
        Assert.Equal(0, fixture.Mutations);
        Assert.Null(fixture.Pending);
    }

    [Fact]
    public async Task Original_version_stale_in_preflight_does_not_dispatch()
    {
        using var fixture = new Fixture { CurrentVersion = ChangedVersion };
        var snapshot = await fixture.LoginAsync();

        var result = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);

        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Recovery.Status);
        Assert.Equal("Catalog.ConcurrencyConflict", Assert.Single(result.Errors).Code);
        Assert.Equal(ChangedVersion, result.Current?.RowVersion);
        Assert.Equal(0, fixture.Mutations);
        Assert.Null(fixture.Pending);
    }

    [Fact]
    public async Task Bare_conflict_never_clears_fence_and_exact_certificate_requires_fresh_baseline()
    {
        using var fixture = new Fixture();
        var snapshot = await fixture.LoginAsync();
        fixture.OnWrite = _ =>
        {
            fixture.CurrentVersion = ChangedVersion;
            return Task.FromResult(SessionClientTests.Json("""
                {"error":{"code":"Catalog.ConcurrencyConflict","message":"Conflict","details":[]}}
                """, HttpStatusCode.Conflict));
        };
        fixture.Resolve = "missing";
        var result = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.Equal("Catalog.ConcurrencyConflict", Assert.Single(result.Errors).Code);
        Assert.NotNull(fixture.Pending);

        fixture.Resolve = "NOT_EXECUTED";
        var certificate = await fixture.Catalog.CheckAsync(snapshot, Token);
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, certificate.Status);
        Assert.Equal("Catalog.ConcurrencyConflict", certificate.RejectionCode);
        fixture.ReadAllowed = false;
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await fixture.Catalog.ConfirmNotExecutedAsync(snapshot, certificate, Token)).Status);
        Assert.NotNull(fixture.Pending);
        fixture.ReadAllowed = true;
        Assert.Equal(RecoveryStatus.ClearedForNewIntent,
            (await fixture.Catalog.ConfirmNotExecutedAsync(snapshot, certificate, Token)).Status);
        Assert.Null(fixture.Pending);
        Assert.Equal(1, fixture.Mutations);
    }

    [Fact]
    public async Task Validation_rejects_invalid_local_input_and_maps_server_errors_to_the_submitted_fields()
    {
        using var fixture = new Fixture();
        var snapshot = await fixture.LoginAsync();
        var invalid = await fixture.Catalog.SubmitAsync(snapshot,
            Update() with { Code = " \t\u00a0", Name = new string('a', 257), Unit = "\0kg" }, Token);
        Assert.Collection(invalid.Errors,
            error => Assert.Equal(new("code", "Validation.Required"), error),
            error => Assert.Equal(new("name", "Validation.MaximumLength"), error),
            error => Assert.Equal(new("unit", "Validation.InvalidCharacter"), error));
        Assert.Equal(0, fixture.Mutations);
        fixture.OnWrite = _ => Task.FromResult(SessionClientTests.Json("""
            {"error":{"code":"Product.DuplicateCode","message":"Do not display server text",
            "details":[{"code":"Product.DuplicateCode","message":"Duplicate","field":"code"}]}}
            """, HttpStatusCode.Conflict));

        var duplicate = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);

        Assert.Equal(new("code", "Product.DuplicateCode"), Assert.Single(duplicate.Errors));
        Assert.Equal(RecoveryStatus.PendingUnknown, duplicate.Recovery.Status);
        Assert.NotNull(fixture.Pending);
        Assert.Equal(1, fixture.Mutations);
    }

    [Fact]
    public async Task Lost_ack_is_resolved_via_protected_read_without_a_second_mutation()
    {
        using var fixture = new Fixture { OnWrite = _ => throw new HttpRequestException("Lost response") };
        var snapshot = await fixture.LoginAsync();

        Assert.Equal(RecoveryStatus.PendingUnknown, (await fixture.Catalog.SubmitAsync(snapshot, Update(), Token)).Recovery.Status);
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await fixture.Catalog.SubmitAsync(snapshot, Update(), Token)).Recovery.Status);
        Assert.Equal(RecoveryStatus.Committed, (await fixture.Catalog.CheckAsync(snapshot, Token)).Status);
        Assert.Equal(1, fixture.Mutations);
        Assert.Equal(1, fixture.Resolutions);
    }

    [Fact]
    public async Task Permission_revoked_at_dispatch_is_reported_without_clearing_pending()
    {
        using var fixture = new Fixture
        {
            OnWrite = _ => Task.FromResult(SessionClientTests.Json("""
                {"error":{"code":"Auth.Forbidden","message":"Denied","details":[]}}
                """, HttpStatusCode.Forbidden))
        };
        var snapshot = await fixture.LoginAsync();

        var result = await fixture.Catalog.SubmitAsync(snapshot, Update(), Token);

        Assert.Equal("MissingPermission", Assert.Single(result.Errors).Code);
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.NotNull(fixture.Pending);
        Assert.Equal(1, fixture.Mutations);
        Assert.Equal(0, fixture.Resolutions);
    }

    [Fact]
    public async Task Product_recovery_does_not_read_or_settle_another_features_operation()
    {
        using var fixture = new Fixture();
        var snapshot = await fixture.LoginAsync();
        var prior = new PendingOperation(Origin, "master-write-v1", Guid.NewGuid(), snapshot.Identity.UserId,
            Guid.NewGuid(), new string('a', 64), "Catalog.customers.Update", "PUT", "/api/v1/catalog/customers/{id}", 3);
        Assert.True(await fixture.TryReserveAsync(prior, Token));

        var recovery = await fixture.Catalog.CheckAsync(snapshot, Token);

        Assert.Equal(RecoveryStatus.OutsideFeature, recovery.Status);
        Assert.Equal(prior, fixture.Pending);
        Assert.Equal(0, fixture.Resolutions);
    }

    private static ProductEdit Update() => new(ProductWriteAction.Update, Original, "A", "New name", "kg", true);

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? Assert.Single(values) : null;

    private sealed class Fixture : HttpMessageHandler, IPendingOperationStore
    {
        private readonly SessionClient _client;
        internal ProductCatalog Catalog { get; }
        internal PendingOperation? Pending { get; private set; }
        internal int Mutations { get; private set; }
        internal int Resolutions { get; private set; }
        internal bool WriteAllowed { get; set; } = true;
        internal bool ReadAllowed { get; set; } = true;
        internal string? Subject { get; set; }
        internal string? Concurrency { get; set; } = "catalog-rowversion-v1";
        internal string[] Kinds { get; set; } = ["Catalog.products.Create", "Catalog.products.Update", "Catalog.products.SetActive"];
        internal string CurrentVersion { get; set; } = Version;
        internal string Resolve { get; set; } = "COMMITTED";
        internal Func<HttpRequestMessage, Task<HttpResponseMessage>>? OnWrite { get; set; }

        internal Fixture()
        {
            _client = new SessionClient(_ => this);
            Catalog = new ProductCatalog(_client, new WriteRecoveryCoordinator(_client, this, _client, _client, _client));
        }

        internal Task<SessionSnapshot> LoginAsync() =>
            _client.LoginAsync(ConnectionProfile.Create("Catalog tests", Origin), "alice", "inert", Token);

        internal HttpResponseMessage Detail() => SessionClientTests.Ok(JsonSerializer.Serialize(new {
            id = 3, code = "A", name = "Product", unit = "kg", isActive = true, rowVersion = CurrentVersion
        }));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.StartsWith("/api/v1/auth/", StringComparison.Ordinal))
                return Task.FromResult(SessionClientTests.Default(path + request.RequestUri.Query));
            if (request.Method != HttpMethod.Get)
            {
                Mutations++;
                return OnWrite?.Invoke(request) ?? Task.FromResult(Detail());
            }
            if (path == "/api/v1/security/permissions/check")
            {
                var permission = request.RequestUri.Query switch
                {
                    "?key=Catalog.Products.Read" => (Key: "Catalog.Products.Read", Allowed: ReadAllowed),
                    "?key=Catalog.Products.Write" => (Key: "Catalog.Products.Write", Allowed: WriteAllowed),
                    _ => throw new InvalidOperationException("Unexpected permission route.")
                };
                return Task.FromResult(SessionClientTests.Ok(JsonSerializer.Serialize(new {
                    permissionKey = Subject ?? permission.Key, isAllowed = permission.Allowed
                })));
            }
            if (path == "/api/v2/operations/context")
            {
                Assert.Equal("master-write-v1", Header(request, "X-MyDmsVn-Master-Write"));
                return Task.FromResult(SessionClientTests.Ok(JsonSerializer.Serialize(new {
                    contractVersion = "master-write-v1", deploymentEpoch = "22222222-2222-4222-8222-222222222222",
                    actorUserId = 1, supportedKinds = Kinds, certifiedNotExecuted = true, catalogConcurrency = Concurrency
                })));
            }
            if (path == ProductPath + "/3")
                return Task.FromResult(Detail());

            var p = Assert.IsType<PendingOperation>(Pending);
            Assert.Equal($"/api/v2/operations/{p.OperationId:D}/resolution", path);
            Assert.Equal(p.Fingerprint, Header(request, "X-MyDmsVn-Operation-Fingerprint"));
            Resolutions++;
            if (Resolve == "missing")
                return Task.FromResult(SessionClientTests.Json("""
                    {"error":{"code":"Operation.NotObserved","message":"Unavailable","details":[]}}
                    """, HttpStatusCode.NotFound));
            bool committed = Resolve == "COMMITTED";
            return Task.FromResult(SessionClientTests.Ok(JsonSerializer.Serialize(new {
                contractVersion = p.Protocol, actorUserId = p.ActorUserId, deploymentEpoch = p.DeploymentEpoch.ToString("D"),
                operationId = p.OperationId.ToString("D"), operationKind = p.Kind, method = p.Method, routeScope = p.RouteScope,
                requestTargetId = p.TargetId, requestFingerprint = p.Fingerprint, state = Resolve, resultId = committed ? (int?)3 : null,
                terminal = committed ? null : new {
                    decisionId = "77777777-7777-4777-8777-777777777777", caseId = $"rv-conflict-{p.OperationId:D}",
                    decidedAtUtc = "2026-11-02T09:10:11.1234567Z"
                },
                rejectionCode = committed ? null : "Catalog.ConcurrencyConflict"
            })));
        }

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) => Task.FromResult(Pending);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            if (Pending is not null) return Task.FromResult(false);
            Pending = pending;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken) => Task.FromResult(Pending == expected && commitIfAuthorized(() => Pending = null));
    }
}
