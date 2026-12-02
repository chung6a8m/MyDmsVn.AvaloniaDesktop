using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.PendingOperations;

return await new Probe().RunAsync(args);

file sealed class Probe
{
    private const string Writer = "vps04a_ci_writer";
    private const string Reader = "vps106a_ci_read";
    private const string RevocableWriter = "vps106a_ci_write";
    private const string CreatedName = "AD-03B Khởi tạo";
    private const string UpdatedName = "AD-03B Cập nhật";
    private const string WinnerName = "AD-03B Thắng xung đột";
    private string scenario = "fixture-admission";

    public async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args.Length == 2 && args[1] is "dispatch" or "recover" or "permission");
            Require(Required("AD03B_LIVE_FIXTURE") == "isolated-development-sql");
            var profile = ConnectionProfile.Create("fixture", Required("AD03B_LIVE_ORIGIN"));
            Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
            var code = Required("AD03B_LIVE_CODE");
            Require(Regex.IsMatch(code, @"\AAD03B-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
            var directory = Required("AD03B_LIVE_JOURNAL");
            Require(Path.IsPathFullyQualified(directory));
            var run = new FixtureRun(args[1], profile, code, directory);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var token = timeout.Token;

            switch (args[0])
            {
                case "customers":
                    await RunFamilyAsync(run, new Family<Customer>(CatalogKind.Customers,
                        (api, id, ct) => api.GetCustomerAsync(id, ct),
                        (api, query, ct) => api.ListCustomersAsync(query, ct),
                        (action, original, name, _, active) => new CustomerEdit(action, original, code, name,
                            action == CatalogWriteAction.Create ? "Địa chỉ thử" : null,
                            action == CatalogWriteAction.Create ? null : "5550101", "0123456789", active),
                        (row, created, _) => row.Address == (created ? "Địa chỉ thử" : null)
                            && row.Phone == (created ? null : "5550101") && row.TaxCode == "0123456789"), token);
                    break;
                case "warehouses":
                    await RunFamilyAsync(run, new Family<Warehouse>(CatalogKind.Warehouses,
                        (api, id, ct) => api.GetWarehouseAsync(id, ct),
                        (api, query, ct) => api.ListWarehousesAsync(query, ct),
                        (action, original, name, _, active) => new WarehouseEdit(action, original, code, name,
                            action == CatalogWriteAction.Create ? null : "Địa chỉ kho thử", active),
                        (row, created, _) => row.Address == (created ? null : "Địa chỉ kho thử")), token);
                    break;
                case "employees":
                    await RunFamilyAsync(run, new Family<Employee>(CatalogKind.Employees,
                        (api, id, ct) => api.GetEmployeeAsync(id, ct),
                        (api, query, ct) => api.ListEmployeesAsync(query, ct),
                        (action, original, name, actor, active) => new EmployeeEdit(action, original, code, name,
                            action == CatalogWriteAction.Create ? "5550102" : null,
                            action == CatalogWriteAction.Create ? null : actor, active),
                        (row, created, actor) => row.Phone == (created ? "5550102" : null)
                            && row.UserId == (created ? null : actor)), token);
                    break;
                default:
                    throw new ArgumentException("Unknown Catalog family.");
            }
            return 0;
        }
        catch (Exception error)
        {
            var kind = error switch
            {
                ClientApiException api => $"{api.Failure}/{api.HttpStatus}",
                ProbeAssertionException probe => $"assertion line {probe.Line}",
                _ => error.GetType().Name
            };
            Console.Error.WriteLine($"FAIL {scenario} [{kind}]");
            return 1;
        }
    }

    private async Task RunFamilyAsync<T>(FixtureRun run, Family<T> family, CancellationToken token) where T : class, IManagedCatalogRow
    {
        var origin = PendingOperation.CanonicalOrigin(run.Profile.Origin);
        var journal = new SqlitePendingOperationStore(run.JournalDirectory);
        var counters = new WireCounters();
        using var client = new SessionClient(cookies => new FaultHandler(counters, StandardHandler(cookies)));
        var catalog = new CatalogMaintenance(client, new WriteRecoveryCoordinator(client, journal, client, client, client));
        var query = new CatalogQuery(run.Code, PageSize: 1);
        var lookup = new LookupQuery(run.Code, 1);
        var savedLookup = new SavedCatalogLookup(client, client);

        void Start(string step) => scenario = $"{family.Segment}/{step}";
        void Pass() => Console.WriteLine($"PASS {scenario}");

        if (run.Phase == "permission")
        {
            Start("revoke-one-family-write-under-open-session");
            var actor = await client.LoginAsync(run.Profile, RevocableWriter, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
            Require((await family.List(client, query, token)).Items.Count == 0);
            var before = await catalog.GetWriteAvailabilityAsync(actor, family.Kind, token);
            Require(before.Create == WriteCapabilityAssessment.Supported && before.Update == WriteCapabilityAssessment.Supported
                && before.SetActive == WriteCapabilityAssessment.Supported);
            Require(await journal.ReadAsync(origin, token) is null);
            var signal = Path.Combine(run.JournalDirectory, "permission.revoked");
            Require(!File.Exists(signal));
            Console.WriteLine($"READY revoke Catalog.{family.Kind}.Write for the synthetic writer.");
            while (!File.Exists(signal))
                await Task.Delay(200, token);
            var rejected = await catalog.SubmitAsync(actor, family.Edit(CatalogWriteAction.Create, null, CreatedName,
                actor.Identity.UserId, true), token);
            Require(rejected.Recovery.Status == RecoveryStatus.AdmissionRejected
                && rejected.Errors.Any(error => error.Code == nameof(WriteCapabilityAssessment.MissingPermission))
                && await journal.ReadAsync(origin, token) is null && counters.Mutations == 0);
            var unaffected = family.Kind == CatalogKind.Customers ? CatalogKind.Warehouses : CatalogKind.Customers;
            Require((await catalog.GetWriteAvailabilityAsync(actor, unaffected, token)).Create == WriteCapabilityAssessment.Supported);
            Pass();
        }
        else if (run.Phase == "dispatch")
        {
            Start("create-under-master-protocol-and-read-typed-fields");
            var writer = await client.LoginAsync(run.Profile, Writer, Required("VPS04A_LIVE_PASSWORD"), token);
            var actorId = writer.Identity.UserId;
            if (family.Kind == CatalogKind.Customers)
            {
                var context = await ((ICatalogWriteApi)client).ReadWriteContextAsync(writer, family.Kind, token);
                Require(context.Operation is { Protocol: "master-write-v1", CatalogConcurrency: "catalog-rowversion-v1",
                    SupportedKinds: { } kinds }
                    && (from entity in new[] { "products", "customers", "warehouses", "employees" }
                        from action in new[] { "Create", "Update", "SetActive" }
                        select $"Catalog.{entity}.{action}").All(kinds.Contains));
            }
            var supported = await catalog.GetWriteAvailabilityAsync(writer, family.Kind, token);
            Require(supported.Create == WriteCapabilityAssessment.Supported && supported.Update == WriteCapabilityAssessment.Supported
                && supported.SetActive == WriteCapabilityAssessment.Supported);
            Require((await catalog.CheckAsync(writer, family.Kind, token)).Status == RecoveryStatus.Clear);
            var create = await catalog.SubmitAsync(writer, family.Edit(CatalogWriteAction.Create, null, CreatedName, actorId, true), token);
            Require(create.Recovery is { Status: RecoveryStatus.Committed, ResultId: > 0 } && counters.Mutations == 1);
            var id = checked((int)create.Recovery.ResultId!.Value);
            var original = await family.Detail(client, id, token);
            Require(original.Id == id && original.Code == run.Code && original.Name == CreatedName && original.IsActive
                && original.RowVersion is { } version && Convert.FromBase64String(version).Length == 8 && family.FieldsMatch(original, true, actorId));
            Pass();

            Start("search-and-active-lookup-use-family-and-stable-identity");
            var page = await family.List(client, query, token);
            Require(page.PageNumber == 1 && page.PageSize == 1 && page.TotalCount == 1 && Equals(page.Items.Single(), original));
            Require((await client.LookupAsync(family.Kind, lookup, token)).Single()
                == new CatalogLookup(id, run.Code, CreatedName, true));
            Require(await savedLookup.ResolveAsync(writer, family.Kind, id, token)
                == new SavedCatalogReference(family.Kind, id, SavedCatalogStatus.Active, run.Code, CreatedName));
            Pass();

            Start("update-original-rowversion-and-reject-stale-editor-before-dispatch");
            var updatedResult = await catalog.SubmitAsync(writer, family.Edit(CatalogWriteAction.Update, original, UpdatedName, actorId, true), token);
            Require(updatedResult.Recovery is { Status: RecoveryStatus.Committed } && updatedResult.Recovery.ResultId == id
                && counters.Mutations == 2);
            var updated = await family.Detail(client, id, token);
            Require(updated.Name == UpdatedName && updated.RowVersion != original.RowVersion
                && family.FieldsMatch(updated, false, actorId));
            var stale = await catalog.SubmitAsync(writer, family.Edit(CatalogWriteAction.Update, original, "AD-03B Cũ", actorId, true), token);
            Require(stale.Recovery.Status == RecoveryStatus.AdmissionRejected
                && stale.Errors.Any(error => error.Code == "Catalog.ConcurrencyConflict") && Equals(stale.Current, updated)
                && counters.Mutations == 2 && await journal.ReadAsync(origin, token) is null);
            Pass();

            Start("real-stale-race-certified-not-executed-requires-fresh-baseline");
            // The other device has a separate durable store and wins after local admission.
            using var remote = new SessionClient(StandardHandler);
            var remoteJournal = new SqlitePendingOperationStore(Path.Combine(run.JournalDirectory, "fixture-remote-device"));
            var remoteCatalog = new CatalogMaintenance(remote, new WriteRecoveryCoordinator(remote, remoteJournal, remote, remote, remote));
            var remoteWriter = await remote.LoginAsync(run.Profile, Writer, Required("VPS04A_LIVE_PASSWORD"), token);
            counters.BeforeMutation = async ct =>
            {
                var remoteResult = await remoteCatalog.SubmitAsync(remoteWriter,
                    family.Edit(CatalogWriteAction.Update, updated, WinnerName, actorId, true), ct);
                Require(remoteResult.Recovery is { Status: RecoveryStatus.Committed } && remoteResult.Recovery.ResultId == id);
            };
            var race = await catalog.SubmitAsync(writer, family.Edit(CatalogWriteAction.Update, updated, "AD-03B Thua xung đột", actorId, true), token);
            Require(counters.Mutations == 3 && counters.Conflicts == 1);
            var exact = race.Recovery.Status == RecoveryStatus.CertifiedNotExecuted
                ? race.Recovery : await catalog.CheckAsync(writer, family.Kind, token);
            Require(exact.Status == RecoveryStatus.CertifiedNotExecuted
                && await journal.ReadAsync(origin, token) is { TargetId: var target, Kind: var kind }
                && target == id && kind == family.Operation(CatalogWriteAction.Update));
            var winner = await family.Detail(client, id, token);
            Require(winner.Name == WinnerName && winner.RowVersion != updated.RowVersion);
            Require((await catalog.ConfirmNotExecutedAsync(writer, family.Kind, exact, token)).Status == RecoveryStatus.ClearedForNewIntent
                && counters.Mutations == 3 && await journal.ReadAsync(origin, token) is null);
            await remote.LogoutAsync(token);
            Pass();

            Start("lost-set-active-ack-keeps-exact-durable-intent-without-replay");
            counters.DropNextAck = true;
            var deactivate = family.Edit(CatalogWriteAction.SetActive, winner, WinnerName, actorId, false);
            var changed = await catalog.SubmitAsync(writer, deactivate, token);
            Require(changed.Recovery.Status == RecoveryStatus.PendingUnknown && counters.Mutations == 4 && counters.DroppedAcks == 1);
            var pending = await journal.ReadAsync(origin, token);
            Require(pending is { Protocol: "master-write-v1" } && pending.TargetId == id
                && pending.Kind == family.Operation(CatalogWriteAction.SetActive));
            var duplicate = await catalog.SubmitAsync(writer, deactivate, token);
            Require(duplicate.Recovery.Status == RecoveryStatus.PendingUnknown
                && counters.Mutations == 4 && await journal.ReadAsync(origin, token) == pending);
            Pass();
        }
        else
        {
            Start("other-actor-is-fenced-after-process-restart");
            var pending = await journal.ReadAsync(origin, token);
            Require(pending is { Protocol: "master-write-v1", TargetId: > 0 }
                && pending.Kind == family.Operation(CatalogWriteAction.SetActive));
            var id = checked((int)pending!.TargetId!.Value);
            var reader = await client.LoginAsync(run.Profile, Reader, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
            var observed = await family.Detail(client, id, token);
            Require(observed.Code == run.Code && observed.Name == WinnerName && !observed.IsActive);
            Require((await catalog.CheckAsync(reader, family.Kind, token)).Status == RecoveryStatus.DifferentActor
                && counters.Resolutions == 0 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) == pending);
            await client.LogoutAsync(token);
            Pass();

            Start("other-family-cannot-steal-or-bypass-origin-fence");
            var writer = await client.LoginAsync(run.Profile, Writer, Required("VPS04A_LIVE_PASSWORD"), token);
            CatalogEdit unrelated = family.Kind == CatalogKind.Customers
                ? new WarehouseEdit(CatalogWriteAction.Create, null, run.Code, CreatedName, null, true)
                : new CustomerEdit(CatalogWriteAction.Create, null, run.Code, CreatedName, null, null, null, true);
            var outside = await catalog.CheckAsync(writer, unrelated.Kind, token);
            var blocked = await catalog.SubmitAsync(writer, unrelated, token);
            Require(outside.Status == RecoveryStatus.OutsideFeature && blocked.Recovery.Status == RecoveryStatus.PendingUnknown
                && counters.Resolutions == 0 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) == pending);
            Pass();

            Start("original-actor-settles-exact-commit-and-reads-inactive-identity");
            var resolution = await catalog.CheckAsync(writer, family.Kind, token);
            Require(resolution is { Status: RecoveryStatus.Committed } && resolution.ResultId == id
                && counters.Resolutions == 1 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) is null);
            var recovered = await family.Detail(client, id, token);
            Require(Equals(recovered, observed) && family.FieldsMatch(recovered, false, writer.Identity.UserId)
                && Equals((await family.List(client, query with { IncludeInactive = true }, token)).Items.Single(), recovered)
                && (await family.List(client, query, token)).Items.Count == 0
                && (await client.LookupAsync(family.Kind, lookup, token)).Count == 0);
            Pass();

            Start("saved-lookup-retains-inactive-and-missing-family-identity");
            Require(await savedLookup.ResolveAsync(writer, family.Kind, id, token)
                == new SavedCatalogReference(family.Kind, id, SavedCatalogStatus.Inactive, run.Code, WinnerName));
            const int missingId = int.MaxValue;
            Require(await savedLookup.ResolveAsync(writer, family.Kind, missingId, token)
                == new SavedCatalogReference(family.Kind, missingId, SavedCatalogStatus.Missing));
            await client.LogoutAsync(token);
            Pass();

            Start("read-only-actor-cannot-submit-changes");
            var actor = await client.LoginAsync(run.Profile, Reader, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
            var denied = await catalog.SubmitAsync(actor, family.Edit(CatalogWriteAction.Update, recovered, "AD-03B Cấm",
                writer.Identity.UserId, false), token);
            Require(denied.Recovery.Status == RecoveryStatus.AdmissionRejected
                && denied.Errors.Any(error => error.Code == nameof(WriteCapabilityAssessment.MissingPermission))
                && counters.Mutations == 0 && await journal.ReadAsync(origin, token) is null);
            Pass();
        }
        await client.LogoutAsync(token);
    }

    private static HttpClientHandler StandardHandler(CookieContainer cookies) =>
        new() { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false };

    private static string Required(string key) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } value ? value
            : throw new InvalidOperationException("Missing isolated fixture configuration.");

    private static void Require(bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertionException(line);
    }
}

file sealed class ProbeAssertionException(int line) : Exception
{
    public int Line { get; } = line;
}

file sealed record FixtureRun(string Phase, ConnectionProfile Profile, string Code, string JournalDirectory);

file sealed record Family<T>(
    CatalogKind Kind,
    Func<IReadApi, int, CancellationToken, Task<T>> Detail,
    Func<IReadApi, CatalogQuery, CancellationToken, Task<ReadPage<T>>> List,
    Func<CatalogWriteAction, T?, string, int, bool, CatalogEdit> Edit,
    Func<T, bool, int, bool> FieldsMatch) where T : class, IManagedCatalogRow
{
    public string Segment => Kind.ToString().ToLowerInvariant();
    public string Operation(CatalogWriteAction action) => $"Catalog.{Segment}.{action}";
}

file sealed class WireCounters
{
    public int Mutations { get; set; }
    public int Resolutions { get; set; }
    public int Conflicts { get; set; }
    public int DroppedAcks { get; set; }
    public bool DropNextAck { get; set; }
    public Func<CancellationToken, Task>? BeforeMutation { get; set; }
}

file sealed class FaultHandler(WireCounters counters, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var mutation = (request.Method == HttpMethod.Post || request.Method == HttpMethod.Put || request.Method == HttpMethod.Patch)
            && path.StartsWith("/api/v1/catalog/", StringComparison.Ordinal);
        if (mutation)
        {
            counters.Mutations++;
            if (counters.BeforeMutation is { } before)
            {
                counters.BeforeMutation = null;
                await before(cancellationToken);
            }
        }
        else if (request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal))
        {
            counters.Resolutions++;
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (mutation && response.StatusCode == HttpStatusCode.Conflict)
            counters.Conflicts++;
        if (!mutation || !response.IsSuccessStatusCode || !counters.DropNextAck)
            return response;
        counters.DropNextAck = false;
        counters.DroppedAcks++;
        response.Dispose();
        throw new HttpRequestException("Injected lost acknowledgement after trusted HTTPS completed.");
    }
}
