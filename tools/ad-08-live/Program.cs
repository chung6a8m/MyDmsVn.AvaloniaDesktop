using System.Net;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.PendingOperations;

return await new Probe().RunAsync(args);

sealed partial class Probe
{
    private const string UserManager = "vps106b_ci_user";
    private const string RoleManager = "vps106b_ci_role";
    private const string CatalogReader = "vps106b_ci_read";
    private const string CombinedManager = "vps04a_ci_writer";
    private const string ProductsRead = "Catalog.Products.Read";
    private const string CustomersRead = "Catalog.Customers.Read";

    private string _scenario = "fixture-admission";
    private ConnectionProfile _profile = null!;
    private string _origin = null!;
    private string _tag = null!;
    private string _directory = null!;
    private SqlitePendingOperationStore _journal = null!;

    public async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args.Length == 1 && args[0] is "dispatch" or "dispatch-revocation" or "recover" or "revoke" or "race" or "race-certified"
                or "membership-dispatch" or "membership-recover");
            Require(Required("AD08_LIVE_FIXTURE") == "isolated-development-sql");
            _profile = ConnectionProfile.Create("fixture", Required("AD08_LIVE_ORIGIN"));
            Require(_profile.Origin.Host == "localhost" && !_profile.Origin.IsDefaultPort);
            _origin = PendingOperation.CanonicalOrigin(_profile.Origin);
            _tag = Required("AD08_LIVE_TAG");
            Require(Regex.IsMatch(_tag, @"\AAD08-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
            _directory = Required("AD08_LIVE_JOURNAL");
            Require(Path.IsPathFullyQualified(_directory));
            _journal = new SqlitePendingOperationStore(_directory);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            switch (args[0])
            {
                case "dispatch":
                case "dispatch-revocation":
                    await DispatchAsync(args[0] == "dispatch-revocation", timeout.Token);
                    break;
                case "recover":
                    await RecoverAsync(timeout.Token);
                    break;
                case "revoke":
                    await RevokeAsync(timeout.Token);
                    break;
                case "race":
                case "race-certified":
                    await RaceAsync(args[0] == "race-certified", timeout.Token);
                    break;
                case "membership-dispatch":
                    await DispatchMembershipConflictAsync(timeout.Token);
                    break;
                case "membership-recover":
                    await RecoverMembershipConflictAsync(timeout.Token);
                    break;
            }
            return 0;
        }
        catch (Exception error)
        {
            var classification = error switch
            {
                ClientApiException api => $"{api.Failure}/{api.HttpStatus}",
                ProbeAssertionException assertion => $"assertion line {assertion.Line}",
                _ => error.GetType().Name
            };
            Console.Error.WriteLine($"FAIL {_scenario} [{classification}]");
            return 1;
        }
    }

    private async Task DispatchAsync(bool exerciseRevocation, CancellationToken token)
    {
        using var catalogClient = Client(new Traffic());
        var roleTraffic = new Traffic();
        using var roleClient = Client(roleTraffic);
        using var userClient = Client(new Traffic());
        using var combinedClient = Client(new Traffic());
        var traffic = new Traffic();
        using var passwordClient = Client(traffic);
        ISecurityApi catalogApi = catalogClient;
        ISecurityApi roleApi = roleClient;
        ISecurityApi userApi = userClient;
        var catalogReader = await LoginAsync(catalogClient, CatalogReader, token);
        var roleManager = await LoginAsync(roleClient, RoleManager, token);
        var userManager = await LoginAsync(userClient, UserManager, token);
        var combinedManager = await LoginAsync(combinedClient, CombinedManager, token);
        var passwordManager = await LoginAsync(passwordClient, UserManager, token);
        var roles = Service(roleClient, _journal);
        var users = Service(userClient, _journal);
        var combined = Service(combinedClient, _journal);
        var passwords = Service(passwordClient, _journal);

        Start("independent-permissions-and-capability");
        var catalog = await catalogApi.ReadPermissionCatalogAsync(catalogReader, token);
        Require(catalog.Items.Any(item => item.Key == CustomersRead) && catalog.CatalogDigest.Length > 0);
        Require(await catalogApi.CheckPermissionAsync(catalogReader, "Security.Permissions.Read", token));
        Require(!await catalogApi.CheckPermissionAsync(catalogReader, "Security.Users.Manage", token));
        await ExpectForbiddenAsync(() => catalogApi.ReadRolesAsync(catalogReader, token));
        await ExpectForbiddenAsync(() => roleApi.ReadUsersAsync(roleManager, token));
        await ExpectForbiddenAsync(() => userApi.ReadPermissionCatalogAsync(userManager, token));
        await ExpectForbiddenAsync(() => userApi.ReadRolesAsync(userManager, token));
        var operation = await roleApi.ReadOperationContextAsync(roleManager, token);
        Require(operation is { Protocol: "master-write-v1", SupportedKinds: { } kinds }
            && SecurityOperations.Kinds.Count == 12 && SecurityOperations.Kinds.All(kinds.Contains));
        Require(await roles.AssessAsync(roleManager, "Security.Role.Create", token) == WriteCapabilityAssessment.Supported);
        Require(await roles.AssessAsync(roleManager, "Security.User.Create", token) == WriteCapabilityAssessment.MissingPermission);
        Require(await _journal.ReadAsync(_origin, token) is null);
        Pass();

        int roleId = await CommitAsync(roles, roleManager, new CreateSecurityRole(_tag, false), token);
        var role = await RoleAsync();
        Require(!role.IsActive);
        await CommitAsync(roles, roleManager, new UpdateSecurityRole(roleId, role.AssignmentRevision, _tag + "-role"), token);
        role = await RoleAsync();
        Require(role.Name == _tag + "-role");
        await CommitAsync(roles, roleManager, new SetSecurityRoleActive(roleId, role.AssignmentRevision, true), token);
        role = await RoleAsync();
        Require(role.IsActive);
        await CommitAsync(roles, roleManager, new SetSecurityRolePermission(roleId, role.AssignmentRevision, ProductsRead, true), token);
        role = await RoleAsync();
        Require(role.PermissionKeys.Contains(ProductsRead));
        await PreviewAndApplyAsync(roles, roleManager, SecurityTarget.Role, roleId, role.AssignmentRevision, token, roleTraffic);
        role = await RoleAsync();
        Require(role.PermissionKeys.Contains(CustomersRead));

        var username = _tag.ToLowerInvariant();
        var initialPassword = Guid.NewGuid().ToString("N") + "a1$";
        int userId = await CommitAsync(users, userManager,
            new CreateSecurityUser(username, _tag, null, false, initialPassword), token);
        var user = await UserAsync();
        Require(user.Username == username && !user.IsActive && user.Email is null);
        await CommitAsync(users, userManager, new UpdateSecurityUser(userId, user.AssignmentRevision, username,
            _tag + "-user", null), token);
        user = await UserAsync();
        Require(user.DisplayName == _tag + "-user");
        await CommitAsync(users, userManager, new SetSecurityUserActive(userId, user.AssignmentRevision, true), token);
        user = await UserAsync();
        Require(user.IsActive);
        await CommitAsync(combined, combinedManager, new SetSecurityUserMembership(userId, user.AssignmentRevision,
            roleId, role.AssignmentRevision, true), token);
        user = await UserAsync();
        Require(user.RoleIds.Contains(roleId) && (await RoleAsync()).MemberUserIds.Contains(userId));
        await CommitAsync(users, userManager, new SetSecurityUserPermission(userId, user.AssignmentRevision, ProductsRead, false), token);
        user = await UserAsync();
        Require(user.DirectDecisions.Any(item => item.PermissionKey == ProductsRead && item.Decision == false));
        await PreviewAndApplyAsync(users, userManager, SecurityTarget.User, userId, user.AssignmentRevision, token);
        user = await UserAsync();
        Require(user.DirectDecisions.Any(item => item.PermissionKey == CustomersRead && item.Decision == true));

        Start("stale-user-revision-is-rejected-before-journal");
        var stale = await passwords.SubmitAsync(passwordManager, new SetSecurityUserActive(userId, 0, false), token);
        Require(stale.Status == RecoveryStatus.AdmissionRejected && traffic.Mutations == 0
            && await _journal.ReadAsync(_origin, token) is null);
        Pass();

        var previousTraffic = new Traffic();
        using var previousSession = Client(previousTraffic);
        if (exerciseRevocation)
        {
            Start("password-target-has-an-independent-live-session");
            var target = await previousSession.LoginAsync(_profile, username, initialPassword, token);
            Require(target.Identity.UserId == userId);
            var products = await ((IReadApi)previousSession).ListCustomersAsync(new CatalogQuery(), token);
            Require(products.Items.Count > 0);
            Pass();
        }

        Start("password-mutation-lost-ack-is-fenced-with-no-secret");
        traffic.DropNextAck = true;
        string newPassword = Required("AD08_LIVE_TARGET_PASSWORD");
        var lostAck = await passwords.SubmitAsync(passwordManager,
            new SetSecurityUserPassword(userId, user.AssignmentRevision, newPassword), token);
        Require(lostAck.Status == RecoveryStatus.PendingUnknown && lostAck.OperationId.HasValue
            && traffic.Mutations == 1 && traffic.DroppedAcks == 1 && traffic.Resolutions == 0);
        var pending = await _journal.ReadAsync(_origin, token);
        Require(pending?.OperationId == lostAck.OperationId && pending.Kind == "Security.User.SetPassword"
            && pending.ActorUserId == passwordManager.Identity.UserId && pending.TargetId == userId);
        Require(pending.Fingerprint != Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(newPassword))));
        Require(!ContainsInJournal(initialPassword) && !ContainsInJournal(newPassword));
        var blocked = await roles.SubmitAsync(roleManager, new CreateSecurityRole(_tag + "-blocked", true), token);
        Require(blocked.Status == RecoveryStatus.PendingUnknown && await _journal.ReadAsync(_origin, token) == pending);
        Console.WriteLine($"OPERATION {pending.Kind} {pending.OperationId:D} {userId}");
        Pass();

        if (exerciseRevocation)
        {
            Start("credential-reset-revokes-access-and-refresh-but-keeps-other-actors");
            try
            {
                await ((IReadApi)previousSession).ListCustomersAsync(new CatalogQuery(), token);
                Require(false);
            }
            catch (ClientApiException error) when (error.Failure == ApiFailure.Unauthorized && error.HttpStatus == 401)
            {
                Require(previousSession.Current is null && previousTraffic.RejectedCustomerReads == 1
                    && previousTraffic.Refreshes == 1 && previousTraffic.RefreshStatus == HttpStatusCode.Unauthorized);
            }
            Require(await catalogApi.CheckPermissionAsync(catalogReader, "Security.Permissions.Read", token)
                && await _journal.ReadAsync(_origin, token) == pending);
            Pass();
        }

        Task<SecurityRole> RoleAsync() => ReadRoleAsync(roleApi, roleManager, roleId, token);
        Task<SecurityUser> UserAsync() => ReadUserAsync(userApi, userManager, userId, token);
    }

    private async Task PreviewAndApplyAsync(SecurityAdministrationService service, SessionSnapshot actor,
        SecurityTarget target, int id, long revision, CancellationToken token, Traffic? traffic = null)
    {
        Start($"read-only-{target.ToString().ToLowerInvariant()}-import-preview");
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            targetType = target.ToString(),
            targetId = id,
            entries = new[] { new { permissionKey = CustomersRead, decision = "Allow" } }
        });
        var reviewed = await service.PreviewImportAsync(actor, target, id, json, token);
        Require(reviewed.Preview.TargetRevision == revision && reviewed.Preview.CatalogDigest.Length > 0
            && reviewed.Preview.Additions.Count == 1 && reviewed.Preview.Additions[0].PermissionKey == CustomersRead
            && await _journal.ReadAsync(_origin, token) is null);
        Pass();
        if (traffic is null)
        {
            await CommitAsync(service, actor, reviewed, token);
            return;
        }

        Start("import-ack-loss-excludes-body-and-recovers-exact-commit");
        int sent = traffic.Mutations;
        traffic.DropNextAck = true;
        var unknown = await service.SubmitAsync(actor, reviewed, token);
        var pending = await _journal.ReadAsync(_origin, token);
        Require(unknown.Status == RecoveryStatus.PendingUnknown && pending is not null
            && pending.Kind == reviewed.Kind && pending.OperationId == unknown.OperationId
            && pending.TargetId == id && traffic.Mutations == sent + 1);
        var escapedJson = JsonSerializer.Serialize(json)[1..^1];
        Require(!ContainsInJournal(json) && !ContainsInJournal(escapedJson));
        var committed = await service.CheckAsync(actor, token);
        Require(committed.Status == RecoveryStatus.Committed && committed.OperationId == pending.OperationId
            && committed.ResultId == id && await _journal.ReadAsync(_origin, token) is null
            && traffic.Mutations == sent + 1);
        Console.WriteLine($"OPERATION {reviewed.Kind} {pending.OperationId:D} {id}");
        Pass();
    }

    private async Task RecoverAsync(CancellationToken token)
    {
        Start("wrong-actor-and-wrong-proof-preserve-the-exact-password-fence");
        var traffic = new Traffic();
        using var client = Client(traffic);
        var service = Service(client, _journal);
        var pending = await _journal.ReadAsync(_origin, token);
        Require(pending is { Kind: "Security.User.SetPassword", TargetId: > 0 });
        var wrongActor = await LoginAsync(client, RoleManager, token);
        var rejected = await service.CheckAsync(wrongActor, token);
        Require(rejected.Status == RecoveryStatus.DifferentActor && traffic.Mutations == 0 && traffic.Resolutions == 0);
        var actor = await LoginAsync(client, UserManager, token);
        var wrongProof = (pending.Fingerprint[0] == 'a' ? "b" : "a") + pending.Fingerprint[1..];
        try
        {
            var unrelated = await ((IOperationRecoveryApi)client).ReadOutcomeAsync(actor,
                pending with { Fingerprint = wrongProof }, token);
            Require(unrelated?.State is not OperationOutcomeState.Committed);
        }
        catch (ClientApiException error) when (error.HttpStatus is 404 or 409)
        {
            // An incompatible proof cannot settle the original pending operation.
        }
        Require(await _journal.ReadAsync(_origin, token) == pending);
        Pass();

        Start("new-process-recovers-exact-committed-password-once");
        var committed = await service.CheckAsync(actor, token);
        Require(committed.Status == RecoveryStatus.Committed && committed.ResultId == pending.TargetId
            && committed.OperationId == pending.OperationId && await _journal.ReadAsync(_origin, token) is null
            && traffic.Mutations == 0);
        using var targetClient = Client(new Traffic());
        var target = await targetClient.LoginAsync(_profile, _tag.ToLowerInvariant(), Required("AD08_LIVE_TARGET_PASSWORD"), token);
        Require(target.Identity.UserId == pending.TargetId);
        Require(!await ((ISecurityApi)targetClient).CheckPermissionAsync(target, ProductsRead, token)
            && await ((ISecurityApi)targetClient).CheckPermissionAsync(target, CustomersRead, token));
        Pass();
    }

    private async Task RevokeAsync(CancellationToken token)
    {
        Start("mid-session-role-revocation-refuses-new-intent");
        var traffic = new Traffic();
        using var client = Client(traffic);
        var actor = await LoginAsync(client, RoleManager, token);
        var service = Service(client, _journal);
        Require(await service.AssessAsync(actor, "Security.Role.Create", token) == WriteCapabilityAssessment.Supported);
        Require(await _journal.ReadAsync(_origin, token) is null);
        var signal = Path.Combine(_directory, "permission.revoked");
        Require(!File.Exists(signal));
        Console.WriteLine("READY revoke Security.Roles.Manage from vps106b_ci_role in this isolated fixture.");
        while (!File.Exists(signal))
            await Task.Delay(100, token);
        var rejected = await service.SubmitAsync(actor, new CreateSecurityRole(_tag + "-revoked", true), token);
        Require(rejected.Status == RecoveryStatus.AdmissionRejected && traffic.Mutations == 0
            && await _journal.ReadAsync(_origin, token) is null);
        Pass();
    }

    private async Task RaceAsync(bool expectCertificate, CancellationToken token)
    {
        Start("server-revision-conflict-retains-pending-after-dispatch");
        var traffic = new Traffic();
        using var client = Client(traffic);
        var actor = await LoginAsync(client, RoleManager, token);
        var api = (ISecurityApi)client;
        var role = (await api.ReadRolesAsync(actor, token)).Single(value => value.Name == _tag + "-role");
        var signal = Path.Combine(_directory, "revision.advanced");
        Require(!File.Exists(signal) && await _journal.ReadAsync(_origin, token) is null);
        traffic.BeforeMutation = async cancellationToken =>
        {
            Console.WriteLine($"READY {role.RoleId} {role.AssignmentRevision}");
            while (!File.Exists(signal))
                await Task.Delay(100, cancellationToken);
        };
        var service = Service(client, _journal);
        var rejected = await service.SubmitAsync(actor,
            new SetSecurityRoleActive(role.RoleId, role.AssignmentRevision, false), token);
        var pending = await _journal.ReadAsync(_origin, token);
        Require(rejected.Status == RecoveryStatus.PendingUnknown && rejected.SecurityIssue == SecurityIssue.RevisionConflict
            && pending is not null && pending.OperationId == rejected.OperationId && pending.TargetId == role.RoleId
            && traffic.Mutations == 1 && traffic.Conflicts == 1);
        var current = await ReadRoleAsync(api, actor, role.RoleId, token);
        Require(current.IsActive && current.AssignmentRevision == role.AssignmentRevision + 1);
        var check = await service.CheckAsync(actor, token);
        Require(await _journal.ReadAsync(_origin, token) == pending && traffic.Mutations == 1);
        Console.WriteLine($"REJECTED_OPERATION {pending.Kind} {pending.OperationId:D} {role.RoleId}");
        if (!expectCertificate)
        {
            Require(check.Status == RecoveryStatus.PendingUnknown);
            Pass();
            return;
        }

        var certificate = check.Certificate;
        Require(check.Status == RecoveryStatus.CertifiedNotExecuted && check.OperationId == pending.OperationId
            && check.Kind == pending.Kind && check.TargetId == pending.TargetId
            && certificate is { RejectionCode: "Security.RevisionConflict" }
            && certificate.CaseId == $"security-conflict-{pending.OperationId:D}");
        Console.WriteLine($"CERTIFICATE {certificate.DecisionId} {certificate.CaseId}");
        Pass();

        Start("exact-certificate-clears-only-after-explicit-confirmation-and-a-fresh-baseline");
        var cleared = await service.ConfirmNotExecutedAsync(actor, check, token);
        Require(cleared.Status == RecoveryStatus.ClearedForNewIntent && cleared.OperationId == pending.OperationId
            && await _journal.ReadAsync(_origin, token) is null && traffic.Mutations == 1);
        var stale = await service.SubmitAsync(actor,
            new SetSecurityRoleActive(role.RoleId, role.AssignmentRevision, false), token);
        Require(stale.Status == RecoveryStatus.AdmissionRejected && await _journal.ReadAsync(_origin, token) is null
            && traffic.Mutations == 1);
        Pass();
    }

    private async Task<int> CommitAsync(SecurityAdministrationService service, SessionSnapshot session,
        SecurityEdit edit, CancellationToken token)
    {
        Start(edit.Kind);
        var result = await service.SubmitAsync(session, edit, token);
        Require(result.Status == RecoveryStatus.Committed && result.ResultId is > 0 && result.OperationId.HasValue
            && await _journal.ReadAsync(_origin, token) is null);
        Console.WriteLine($"OPERATION {edit.Kind} {result.OperationId:D} {result.ResultId}");
        Pass();
        return checked((int)result.ResultId.Value);
    }

    private static async Task<SecurityUser> ReadUserAsync(ISecurityApi api, SessionSnapshot actor, int id,
        CancellationToken token) => (await api.ReadUsersAsync(actor, token)).Single(row => row.UserId == id);

    private static async Task<SecurityRole> ReadRoleAsync(ISecurityApi api, SessionSnapshot actor, int id,
        CancellationToken token) => (await api.ReadRolesAsync(actor, token)).Single(row => row.RoleId == id);

    private static async Task ExpectForbiddenAsync<T>(Func<Task<T>> request)
    {
        try
        {
            await request();
        }
        catch (ClientApiException error) when (error.HttpStatus == 403)
        {
            return;
        }
        Require(false);
    }

    private Task<SessionSnapshot> LoginAsync(SessionClient client, string username, CancellationToken token) =>
        client.LoginAsync(_profile, username, username == CombinedManager
            ? Environment.GetEnvironmentVariable("AD08_LIVE_WRITER_PASSWORD") ?? Required("AD08_LIVE_ACTOR_PASSWORD")
            : Required("AD08_LIVE_ACTOR_PASSWORD"), token);

    private static SessionClient Client(Traffic traffic) =>
        new(cookies => new ProbeHandler(traffic, new HttpClientHandler
        {
            CookieContainer = cookies,
            UseCookies = true,
            AllowAutoRedirect = false
        }));

    private static SecurityAdministrationService Service(SessionClient client, SqlitePendingOperationStore journal) =>
        new(client, client, new WriteRecoveryCoordinator(client, journal, client, client, client));

    private bool ContainsInJournal(string value)
    {
        var utf8 = Encoding.UTF8.GetBytes(value);
        var utf16 = Encoding.Unicode.GetBytes(value);
        return Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories).Any(path =>
        {
            var bytes = File.ReadAllBytes(path);
            return bytes.AsSpan().IndexOf(utf8) >= 0 || bytes.AsSpan().IndexOf(utf16) >= 0;
        });
    }

    private static string Required(string key) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } value ? value
            : throw new InvalidOperationException("Missing isolated fixture configuration.");

    private void Start(string scenario) => _scenario = scenario;
    private void Pass() => Console.WriteLine($"PASS {_scenario}");

    private static void Require([DoesNotReturnIf(false)] bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertionException(line);
    }
}

file sealed class ProbeAssertionException(int line) : Exception
{
    public int Line { get; } = line;
}

sealed class Traffic
{
    public int Mutations { get; set; }
    public int Resolutions { get; set; }
    public int DroppedAcks { get; set; }
    public int Conflicts { get; set; }
    public int RejectedCustomerReads { get; set; }
    public int Refreshes { get; set; }
    public HttpStatusCode? RefreshStatus { get; set; }
    public List<HttpStatusCode> UserReads { get; } = [];
    public List<HttpStatusCode> RoleReads { get; } = [];
    public bool DropNextAck { get; set; }
    public Func<CancellationToken, Task>? BeforeMutation { get; set; }
}

file sealed class ProbeHandler(Traffic traffic, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var path = request.RequestUri!.AbsolutePath;
        bool mutation = request.Method == HttpMethod.Post &&
            path is "/api/v1/security/mutations" or "/api/v1/security/import/apply";
        if (mutation)
        {
            traffic.Mutations++;
            if (traffic.BeforeMutation is { } before)
                await before(token);
        }
        else if (request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal))
            traffic.Resolutions++;

        var response = await base.SendAsync(request, token);
        if (request.Method == HttpMethod.Get && path == "/api/v1/security/users")
            traffic.UserReads.Add(response.StatusCode);
        if (request.Method == HttpMethod.Get && path == "/api/v1/security/roles")
            traffic.RoleReads.Add(response.StatusCode);
        if (request.Method == HttpMethod.Get && path == "/api/v1/catalog/customers" && response.StatusCode == HttpStatusCode.Unauthorized)
            traffic.RejectedCustomerReads++;
        if (request.Method == HttpMethod.Post && path == "/api/v1/auth/refresh")
        {
            traffic.Refreshes++;
            traffic.RefreshStatus = response.StatusCode;
        }
        if (mutation && response.StatusCode == HttpStatusCode.Conflict)
            traffic.Conflicts++;
        if (!mutation || !response.IsSuccessStatusCode || !traffic.DropNextAck)
            return response;
        traffic.DropNextAck = false;
        traffic.DroppedAcks++;
        response.Dispose();
        throw new HttpRequestException("Injected lost acknowledgement after trusted HTTPS completed.");
    }
}
