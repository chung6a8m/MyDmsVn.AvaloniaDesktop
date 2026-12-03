using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using MyDmsVn.Client.Api.Security;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using Xunit;

namespace MyDmsVn.Client.Api.Tests;

public sealed class SecurityTransportTests
{
    private const string TargetJson = "  {\r\n \"name\": \"quyền\" \r\n} ";
    private static readonly Guid Epoch = new("11111111-1111-4111-8111-111111111111");
    private const long Revision = 9_007_199_254_740_993L;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("0", true)]
    [InlineData("9007199254740993", true)]
    [InlineData("9223372036854775807", true)]
    [InlineData("9223372036854775808", false)]
    [InlineData("\"9007199254740993\"", false)]
    [InlineData("-1", false)]
    [InlineData("-0", false)]
    [InlineData("1.0", false)]
    [InlineData("1e0", false)]
    public async Task User_read_requires_a_nonnegative_int64_json_revision(string revision, bool valid)
    {
        using var fixture = new Fixture((_, path, _) => path switch
        {
            "/api/v1/security/users" => SessionClientTests.Ok(
                $$"""[{"userId":3,"username":"operator","displayName":"Operator","email":null,"isActive":true,"assignmentRevision":{{revision}},"roleIds":[7],"directDecisions":[{"permissionKey":"Security.Permissions.Read","decision":false}],"isProtectedAccount":true}]"""),
            _ => SessionClientTests.Default(path)
        });
        var session = await fixture.LoginAsync();
        if (!valid)
        {
            var error = await Assert.ThrowsAsync<ClientApiException>(() => fixture.Api.ReadUsersAsync(session, Token));
            Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
            return;
        }

        var user = Assert.Single(await fixture.Api.ReadUsersAsync(session, Token));
        Assert.Equal(long.Parse(revision, System.Globalization.CultureInfo.InvariantCulture), user.AssignmentRevision);
        Assert.Equal(7, Assert.Single(user.RoleIds));
        Assert.False(Assert.Single(user.DirectDecisions).Decision);
        Assert.True(user.IsProtectedAccount);
    }

    [Fact]
    public async Task Duplicate_subject_id_cannot_be_used_as_an_authorized_baseline()
    {
        const string role = """{"roleId":7,"name":"Reviewers","isActive":true,"assignmentRevision":0,"memberUserIds":[],"permissionKeys":[]}""";
        using var fixture = new Fixture((_, path, _) => path == "/api/v1/security/roles"
            ? SessionClientTests.Ok($"[{role},{role}]") : SessionClientTests.Default(path));
        var session = await fixture.LoginAsync();

        var error = await Assert.ThrowsAsync<ClientApiException>(() => fixture.Api.ReadRolesAsync(session, Token));

        Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
    }

    [Fact]
    public async Task Security_reads_match_exact_routes_and_permission_check_subject()
    {
        const string key = "Security.Roles.Manage&key=other";
        using var fixture = new Fixture((request, path, _) => path switch
        {
            "/api/v1/security/roles" => SessionClientTests.Ok(
                """[{"roleId":7,"name":"Reviewers","isActive":true,"assignmentRevision":9007199254740993,"memberUserIds":[3],"permissionKeys":["Security.Roles.Manage"]}]"""),
            "/api/v1/security/permissions/catalog" => SessionClientTests.Ok(
                """{"applicationVersion":"1.0","catalogDigest":"opaque-digest","items":[{"key":"Security.Roles.Manage","module":"Security","description":"Manage roles","status":"Active"}]}"""),
            "/api/v1/security/permissions/check?key=Security.Roles.Manage%26key%3Dother" => SessionClientTests.Ok(
                """{"permissionKey":"Security.Roles.Manage&key=other","isAllowed":true}"""),
            "/api/v1/security/permissions/check?key=Security.Roles.Manage" => SessionClientTests.Ok(
                """{"permissionKey":"Security.Users.Manage","isAllowed":true}"""),
            "/api/v2/operations/context" => Context(request),
            _ => SessionClientTests.Default(path)
        });
        var session = await fixture.LoginAsync();

        var role = Assert.Single(await fixture.Api.ReadRolesAsync(session, Token));
        Assert.Equal(Revision, role.AssignmentRevision);
        Assert.Equal(3, Assert.Single(role.MemberUserIds));
        var catalog = await fixture.Api.ReadPermissionCatalogAsync(session, Token);
        Assert.Equal("opaque-digest", catalog.CatalogDigest);
        Assert.Equal("Security.Roles.Manage", Assert.Single(catalog.Items).Key);
        Assert.True(await fixture.Api.CheckPermissionAsync(session, key, Token));
        var mismatch = await Assert.ThrowsAsync<ClientApiException>(() =>
            fixture.Api.CheckPermissionAsync(session, "Security.Roles.Manage", Token));
        Assert.Equal(ApiFailure.InvalidResponse, mismatch.Failure);
        var context = await fixture.Api.ReadOperationContextAsync(session, Token);
        Assert.Contains("Security.Role.Import", context!.SupportedKinds!);

        static System.Net.Http.HttpResponseMessage Context(HttpRequestMessage request)
        {
            Assert.Equal("master-write-v1", Assert.Single(request.Headers.GetValues("X-MyDmsVn-Master-Write")));
            return SessionClientTests.Ok(
                """{"contractVersion":"master-write-v1","deploymentEpoch":"11111111-1111-4111-8111-111111111111","actorUserId":1,"supportedKinds":["Security.Role.Import"],"certifiedNotExecuted":false}""");
        }
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(8, false)]
    public async Task Preview_uses_exact_body_without_mutation_headers_and_fences_target(int returnedId, bool valid)
    {
        using var fixture = new Fixture((request, path, _) =>
        {
            if (path != "/api/v1/security/import/preview")
                return SessionClientTests.Default(path);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.DoesNotContain(request.Headers, header => header.Key is "Idempotency-Key" or
                "X-MyDmsVn-Master-Write" or "X-MyDmsVn-Operation-Fingerprint" or "X-MyDmsVn-Deployment-Epoch");
            return SessionClientTests.Ok(
                $$"""{"import":{"schemaVersion":1,"targetType":0,"targetId":{{returnedId}},"entries":[{"permissionKey":"Security.Permissions.Read","granted":true}]},"targetName":"Operator","targetRevision":9007199254740993,"catalogDigest":"opaque-digest","additions":[{"permissionKey":"Security.Permissions.Read","granted":true}]}""");
        });
        var session = await fixture.LoginAsync();

        if (valid)
        {
            var preview = await fixture.Api.PreviewImportAsync(session, SecurityTarget.User, 3, TargetJson, Token);
            Assert.Equal(Revision, preview.TargetRevision);
            Assert.Equal("opaque-digest", preview.CatalogDigest);
            Assert.True(Assert.Single(preview.Additions).Granted);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ClientApiException>(() =>
                fixture.Api.PreviewImportAsync(session, SecurityTarget.User, 3, TargetJson, Token));
            Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
        }

        var observed = Assert.Single(fixture.Requests, request => request.Path == "/api/v1/security/import/preview");
        using var body = JsonDocument.Parse(observed.Body!);
        Assert.Equal(0, body.RootElement.GetProperty("targetType").GetInt32());
        Assert.Equal(3, body.RootElement.GetProperty("targetId").GetInt32());
        Assert.Equal(TargetJson, body.RootElement.GetProperty("json").GetString());
        Assert.Equal(3, body.RootElement.EnumerateObject().Count());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "NotFound")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Operation.Unavailable")]
    public async Task Unavailable_master_context_keeps_preview_available_and_apply_blocked(HttpStatusCode status, string code)
    {
        using var fixture = new Fixture((_, path, _) => path switch
        {
            "/api/v2/operations/context" => SessionClientTests.Json(
                $$"""{"error":{"code":"{{code}}","message":"Unavailable","details":[]} }""", status),
            "/api/v1/security/permissions/check?key=Security.Users.Manage" => SessionClientTests.Ok(
                """{"permissionKey":"Security.Users.Manage","isAllowed":true}"""),
            "/api/v1/security/import/preview" => SessionClientTests.Ok(
                """{"import":{"schemaVersion":1,"targetType":0,"targetId":3,"entries":[]},"targetName":"Operator","targetRevision":0,"catalogDigest":"opaque-digest","additions":[]}"""),
            _ => SessionClientTests.Default(path)
        });
        var session = await fixture.LoginAsync();
        var reviewed = await fixture.Administration.PreviewImportAsync(session, SecurityTarget.User, 3, TargetJson, Token);
        Assert.Equal(0, reviewed.Preview.TargetRevision);

        var result = await fixture.Administration.SubmitAsync(session, reviewed, Token);

        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Status);
        Assert.Equal(SecurityIssue.CapabilityUnavailable, result.SecurityIssue);
        Assert.Single(fixture.Requests, request => request.Path == "/api/v1/security/import/preview");
        Assert.DoesNotContain(fixture.Requests, request => request.Path == "/api/v1/security/import/apply");
        Assert.Null(fixture.Pending);
    }

    [Theory]
    [InlineData(0, 0, "Security.User.Create",
        """{"target":0,"operation":0,"name":"new-user","displayName":"New user","email":null,"isActive":false,"password":"test-only-value"}""")]
    [InlineData(0, 1, "Security.User.Update",
        """{"target":0,"operation":1,"targetId":3,"name":"edited","displayName":"Edited user","email":"sample@example.test","expectedRevision":9007199254740993}""")]
    [InlineData(0, 2, "Security.User.SetActive",
        """{"target":0,"operation":2,"targetId":3,"isActive":false,"expectedRevision":9007199254740993}""")]
    [InlineData(0, 3, "Security.User.SetPassword",
        """{"target":0,"operation":3,"targetId":3,"password":"test-only-value","expectedRevision":9007199254740993}""")]
    [InlineData(0, 4, "Security.User.SetMembership",
        """{"target":0,"operation":4,"targetId":3,"relatedId":7,"isActive":true,"expectedRevision":9007199254740993,"expectedRelatedRevision":9007199254740994}""")]
    [InlineData(0, 5, "Security.User.SetPermission",
        """{"target":0,"operation":5,"targetId":3,"permissionKey":"Catalog.Customers.Read","decision":null,"expectedRevision":9007199254740993}""")]
    [InlineData(1, 0, "Security.Role.Create",
        """{"target":1,"operation":0,"name":"New role","isActive":null}""")]
    [InlineData(1, 1, "Security.Role.Update",
        """{"target":1,"operation":1,"targetId":3,"name":"Renamed role","expectedRevision":9007199254740993}""")]
    [InlineData(1, 2, "Security.Role.SetActive",
        """{"target":1,"operation":2,"targetId":3,"isActive":true,"expectedRevision":9007199254740993}""")]
    [InlineData(1, 5, "Security.Role.SetPermission",
        """{"target":1,"operation":5,"targetId":3,"permissionKey":"Catalog.Customers.Read","decision":false,"expectedRevision":9007199254740993}""")]
    public async Task Each_mutation_has_its_own_scope_and_exact_numeric_wire_payload(
        int target, int operation, string kind, string payload)
    {
        SecurityEdit edit = (target, operation) switch
        {
            (0, 0) => new CreateSecurityUser("new-user", "New user", null, false, "test-only-value"),
            (0, 1) => new UpdateSecurityUser(3, Revision, "edited", "Edited user", "sample@example.test"),
            (0, 2) => new SetSecurityUserActive(3, Revision, false),
            (0, 3) => new SetSecurityUserPassword(3, Revision, "test-only-value"),
            (0, 4) => new SetSecurityUserMembership(3, Revision, 7, Revision + 1, true),
            (0, 5) => new SetSecurityUserPermission(3, Revision, "Catalog.Customers.Read", null),
            (1, 0) => new CreateSecurityRole("New role", null),
            (1, 1) => new UpdateSecurityRole(3, Revision, "Renamed role"),
            (1, 2) => new SetSecurityRoleActive(3, Revision, true),
            (1, 5) => new SetSecurityRolePermission(3, Revision, "Catalog.Customers.Read", false),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        using var fixture = new Fixture((_, path, _) => SessionClientTests.Default(path));
        var session = await fixture.LoginAsync();

        using var actual = JsonDocument.Parse(SecurityWriteCodec.Encode(edit));
        using var expected = JsonDocument.Parse(payload);
        Assert.True(JsonElement.DeepEquals(expected.RootElement, actual.RootElement));

        var intent = fixture.Api.PrepareWrite(session, Epoch, edit);
        Assert.Equal(kind, intent.Identity.Kind);
        Assert.Equal("POST", intent.Identity.Method);
        Assert.Equal("/api/v1/security/mutations", intent.Identity.RouteScope);
        Assert.Equal(operation == 0 ? null : 3L, intent.Identity.TargetId);
        Assert.Equal(operation == 0 ? null : "9007199254740993", intent.OriginalVersion);
        Assert.Matches("^[0-9a-f]{64}$", intent.Identity.Fingerprint);
        Assert.NotEqual(intent.Identity.Fingerprint, fixture.Api.PrepareWrite(session, Epoch, edit).Identity.Fingerprint);
        Assert.Equal(kind, edit.ToString());
    }

    [Theory]
    [InlineData(SecurityTarget.User)]
    [InlineData(SecurityTarget.Role)]
    public async Task Import_apply_dispatches_only_the_reviewed_text_with_the_persisted_master_identity(SecurityTarget target)
    {
        string kind = $"Security.{target}.Import";
        string permission = $"Security.{target}s.Manage";
        string json = $$"""
            {
              "schemaVersion": 1,
              "targetType": "{{target}}",
              "targetId": 3,
              "entries": [{ "permissionKey": "Catalog.Customers.Read", "decision": "Allow" }]
            }
            """;
        using var fixture = new Fixture((request, path, pending) => path switch
        {
            "/api/v2/operations/context" => SessionClientTests.Ok(
                $$"""{"contractVersion":"master-write-v1","deploymentEpoch":"{{Epoch:D}}","actorUserId":1,"supportedKinds":["{{kind}}"],"certifiedNotExecuted":false}"""),
            _ when path == "/api/v1/security/permissions/check?key=" + permission => SessionClientTests.Ok(
                $$"""{"permissionKey":"{{permission}}","isAllowed":true}"""),
            "/api/v1/security/roles" => SessionClientTests.Ok(
                """[{"roleId":3,"name":"Reviewers","isActive":true,"assignmentRevision":9007199254740993,"memberUserIds":[],"permissionKeys":[]}]"""),
            "/api/v1/security/users" => SessionClientTests.Ok(
                """[{"userId":3,"username":"operator","displayName":"Operator","isActive":true,"assignmentRevision":9007199254740993,"roleIds":[],"directDecisions":[]}]"""),
            "/api/v1/security/import/preview" => SessionClientTests.Ok(
                $$"""{"import":{"schemaVersion":1,"targetType":{{(int)target}},"targetId":3,"entries":[{"permissionKey":"Catalog.Customers.Read","granted":true}]},"targetName":"Synthetic target","targetRevision":9007199254740993,"catalogDigest":"opaque-digest","additions":[{"permissionKey":"Catalog.Customers.Read","granted":true}]}"""),
            "/api/v1/security/import/apply" => RespondToApply(request, pending),
            _ when path.StartsWith("/api/v2/operations/", StringComparison.Ordinal) => RespondToResolution(path, pending),
            _ => SessionClientTests.Default(path)
        });
        var session = await fixture.LoginAsync();
        var reviewed = await fixture.Administration.PreviewImportAsync(session, target, 3, json, Token);
        Assert.DoesNotContain(fixture.Requests, request => request.Path == "/api/v1/security/import/apply");

        var result = await fixture.Administration.SubmitAsync(session, reviewed, Token);

        Assert.Equal(RecoveryStatus.Committed, result.Status);
        Assert.Equal(3L, result.ResultId);
        Assert.Null(fixture.Pending);
        var dispatched = Assert.Single(fixture.Requests, request => request.Path == "/api/v1/security/import/apply");
        using var body = JsonDocument.Parse(dispatched.Body!);
        Assert.Equal(json, body.RootElement.GetProperty("json").GetString());
        Assert.Equal((int)target, body.RootElement.GetProperty("targetType").GetInt32());
        Assert.Equal(3, body.RootElement.GetProperty("targetId").GetInt32());
        Assert.Equal(Revision, body.RootElement.GetProperty("expectedTargetRevision").GetInt64());
        Assert.Equal("opaque-digest", body.RootElement.GetProperty("expectedCatalogDigest").GetString());
        Assert.Equal(5, body.RootElement.EnumerateObject().Count());

        HttpResponseMessage RespondToApply(HttpRequestMessage request, PendingOperation? stored)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            var pending = Assert.IsType<PendingOperation>(stored);
            Assert.Equal(kind, pending.Kind);
            Assert.Equal(3L, pending.TargetId);
            Assert.Equal("master-write-v1", Assert.Single(request.Headers.GetValues("X-MyDmsVn-Master-Write")));
            Assert.Equal(pending.OperationId.ToString("D"), Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            Assert.Equal(pending.Fingerprint, Assert.Single(request.Headers.GetValues("X-MyDmsVn-Operation-Fingerprint")));
            Assert.False(request.Headers.Contains("X-MyDmsVn-Catalog-RowVersion"));
            return SessionClientTests.Ok("""{"targetRevision":9007199254740994,"changed":true,"addedCount":1}""");
        }

        HttpResponseMessage RespondToResolution(string path, PendingOperation? stored)
        {
            var pending = Assert.IsType<PendingOperation>(stored);
            Assert.Equal($"/api/v2/operations/{pending.OperationId:D}/resolution", path);
            return SessionClientTests.Ok(
                $$"""{"contractVersion":"master-write-v1","operationId":"{{pending.OperationId:D}}","deploymentEpoch":"{{Epoch:D}}","actorUserId":1,"operationKind":"{{kind}}","method":"POST","routeScope":"/api/v1/security/import/apply","requestTargetId":3,"requestFingerprint":"{{pending.Fingerprint}}","state":"COMMITTED","resultId":3,"security":{"revision":9007199254740994,"changed":true,"addedCount":1} }""");
        }
    }

    private sealed class Fixture : IDisposable, IPendingOperationStore
    {
        private readonly SessionClient _client;

        internal Fixture(Func<HttpRequestMessage, string, PendingOperation?, HttpResponseMessage> send)
        {
            _client = new SessionClient(_ => new SessionClientTests.Script((request, path) =>
                Task.FromResult(send(request, path, Pending)), Requests));
        }

        internal ConcurrentQueue<SessionClientTests.ObservedRequest> Requests { get; } = new();
        internal ISecurityApi Api => _client;
        internal SecurityAdministrationService Administration => new(Api, _client,
            new WriteRecoveryCoordinator(_client, this, _client, _client, _client));
        internal PendingOperation? Pending { get; private set; }

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) =>
            Task.FromResult(Pending);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            Assert.Null(Pending);
            Pending = pending;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken)
        {
            Assert.Equal(Pending, expected);
            return Task.FromResult(commitIfAuthorized(() => Pending = null));
        }

        internal Task<SessionSnapshot> LoginAsync() => _client.LoginAsync(
            ConnectionProfile.Create("security", "https://security.example"), "operator", "synthetic", Token);

        public void Dispose() => _client.Dispose();
    }
}
