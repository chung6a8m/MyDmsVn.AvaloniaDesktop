using System.Globalization;
using System.Net;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Contracts.Tests.Harness;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.PendingOperations;

var phase = args.Length == 1 ? args[0] : "";
var scenario = "fixture-admission";
try
{
    if (phase is not ("blocked" or "dispatch" or "abort" or "recover" or "web4-dispatch" or "web4-recover")
        || Required("AD02B_LIVE_FIXTURE") != "isolated-development-sql")
        throw new InvalidOperationException("Use a disposable Development SQL fixture.");
    var profile = ConnectionProfile.Create("fixture", Required("AD02B_LIVE_ORIGIN"));
    if (profile.Origin.Host != "localhost" || profile.Origin.IsDefaultPort)
        throw new InvalidOperationException("Expected a dedicated loopback HTTPS port.");

    var journalPath = Required("AD02B_LIVE_JOURNAL");
    if (phase == "web4-dispatch")
    {
        scenario = "web4-fixture-persist-before-one-https-post";
        await LegacyWeb4Probe.DispatchAsync(profile, journalPath, DraftWire(), Required("VPS04A_LIVE_PASSWORD"));
        Pass(scenario);
        return 0;
    }
    if (phase == "web4-recover")
    {
        scenario = "web4-candidate-authorized-exact-readback";
        await LegacyWeb4Probe.RecoverAsync(profile, journalPath, Required("VPS04A_LIVE_PASSWORD"),
            Required("VPS04A_LIVE_DENIED_PASSWORD"));
        return 0;
    }

    var journal = new SqlitePendingOperationStore(journalPath);
    var counters = new WireCounters();
    using var client = new SessionClient(cookies => new LostAckHandler(counters, phase,
        new HttpClientHandler { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false }));
    var coordinator = new WriteRecoveryCoordinator(client, journal, client, client, client);
    var sales = new SalesDraftService(client, coordinator);
    var (submission, fingerprint) = DraftFixture();
    var origin = PendingOperation.CanonicalOrigin(profile.Origin);
    var token = CancellationToken.None;

    if (phase is "blocked" or "dispatch" or "abort")
    {
        scenario = "authenticate-synthetic-writer";
        var writer = await client.LoginAsync(profile, "vps04a_ci_writer", Required("VPS04A_LIVE_PASSWORD"), token);

        if (phase == "blocked")
        {
            scenario = "unreadable-journal-refuses-write-before-https-dispatch";
            Directory.CreateDirectory(journalPath);
            var storeFile = Path.Combine(journalPath, "pending-operations.sqlite3");
            using (var fixture = new FileStream(storeFile, FileMode.CreateNew, FileAccess.Write))
                fixture.Write("Not a SQLite database."u8);
            var blocked = (await sales.SubmitAsync(writer, submission, token)).Recovery;
            Require(blocked.Status == RecoveryStatus.StorageUnavailable && counters.Mutations == 0);
            Require(File.ReadAllBytes(storeFile).AsSpan().SequenceEqual("Not a SQLite database."u8));
            await client.LogoutAsync(token);
            Pass(scenario);
            return 0;
        }

        scenario = "test-starts-with-empty-fence";
        Require((await coordinator.CheckAsync(writer, token)).Status == RecoveryStatus.Clear);
        Pass(scenario);

        scenario = "lost-ack-leaves-durable-exact-identity-after-one-post";
        var reservation = new WriteReservation();
        var result = (await sales.SubmitAsync(writer, submission, token, reservation: reservation)).Recovery;
        Require(phase == "dispatch");
        Require(result.Status == RecoveryStatus.PendingUnknown && counters.Mutations == 1 && counters.Acks == 1);
        var pending = await journal.ReadAsync(origin, token);
        Require(pending is { Protocol: "web5-resolution-v1", Kind: "Sales.Create", TargetId: null }
            && pending.ActorUserId == writer.Identity.UserId && pending.Fingerprint == fingerprint
            && pending.OperationId == reservation.ReservedOperationId && counters.Resolutions == 0);
        await client.LogoutAsync(token);
        Require(await journal.ReadAsync(origin, token) == pending);
        Pass(scenario);
    }
    else
    {
        scenario = "reopened-profile-under-different-actor-holds-fence-without-resolution-read";
        var alias = ConnectionProfile.Create("same origin alternate profile", profile.Origin.AbsoluteUri);
        var other = await client.LoginAsync(alias, "vps04a_ci_denied", Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
        var pending = await journal.ReadAsync(origin, token) ?? throw new InvalidOperationException();
        Require((await coordinator.CheckAsync(other, token)).Status == RecoveryStatus.DifferentActor);
        Require(counters.Resolutions == 0 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) == pending);
        await client.LogoutAsync(token);
        Pass(scenario);

        scenario = "reopened-original-actor-reads-committed-and-settles-with-zero-posts";
        var writer = await client.LoginAsync(alias, "vps04a_ci_writer", Required("VPS04A_LIVE_PASSWORD"), token);
        Require((await coordinator.CheckAsync(writer, token)).Status == RecoveryStatus.OutsideFeature
            && counters.Resolutions == 0 && await journal.ReadAsync(origin, token) == pending);
        Require(pending.Fingerprint == fingerprint);
        Require(await sales.CheckAsync(writer, pending, submission, token) is { Status: RecoveryStatus.Committed, ResultId: > 0 });
        Require(counters.Resolutions == 1 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) is null);
        Pass(scenario);

        scenario = "unobserved-prepared-intent-keeps-fence";
        pending = pending with { OperationId = Guid.NewGuid() };
        Require(await journal.TryReserveAsync(pending, token));
        Require((await sales.CheckAsync(writer, pending, submission, token)).Status == RecoveryStatus.PendingUnknown);
        Require(counters.NotObserved == 1 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) == pending);
        await client.LogoutAsync(token);
        Pass(scenario);
    }
    return 0;
}
catch (Exception error)
{
    string reason = error is ClientApiException api ? $"{api.Failure}/{api.HttpStatus}" : error.GetType().Name;
    Console.Error.WriteLine($"FAIL {scenario} [{reason}]");
    return 1;
}

static string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
    ? value : throw new InvalidOperationException("Missing isolated fixture configuration.");
static int Id(string subject) => int.Parse(Required($"VPS04A_LIVE_{subject}_ID"), CultureInfo.InvariantCulture);
static void Pass(string scenario) => Console.WriteLine($"PASS {scenario}");
static void Require(bool condition)
{
    if (!condition) throw new InvalidOperationException("Unexpected fixture result.");
}

static (SalesSubmission Submission, string Fingerprint) DraftFixture()
{
    var draft = DraftWire();
    var submittedLines = draft.Lines.Select((line, index) => new SalesSubmittedLine(
        new Guid(index + 1, 0, 0, new byte[8]), null, line.ProductId, line.Qty, line.UnitPrice, line.Gift)).ToArray();
    var submission = new SalesSubmission(draft.SaleDate, draft.CustomerId, draft.WarehouseId,
        draft.EmployeeId, draft.Note, submittedLines);

    // Both processes recreate the same synthetic snapshot. The contract harness
    // independently verifies the durable identity against its pinned fingerprint.
    var proof = CanonicalIntent.Hash(new("Sales.Create", "POST", "/api/v1/sales-receipts", null, new SalesPayload(draft)));
    return (submission, proof);
}

static SalesDocumentWire DraftWire() => new(new DateOnly(2024, 2, 29), Id("CUSTOMER"), Id("WAREHOUSE"),
    Id("EMPLOYEE"), "AD-02B disposable HTTPS exercise",
    [new(0, Id("PRODUCT"), 1.25m, 2m, false), new(0, Id("PRODUCT"), 2m, 3m, true)]);

file sealed class WireCounters
{
    public int Mutations;
    public int Acks;
    public int Resolutions;
    public int NotObserved;
}

file sealed class LostAckHandler(WireCounters counters, string phase, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        bool mutation = request.Method == HttpMethod.Post && path == "/api/v1/sales-receipts";
        bool resolution = request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal);
        if (mutation) Interlocked.Increment(ref counters.Mutations);
        if (resolution) Interlocked.Increment(ref counters.Resolutions);
        var response = await base.SendAsync(request, cancellationToken);
        if (resolution && response.StatusCode == HttpStatusCode.NotFound)
            Interlocked.Increment(ref counters.NotObserved);
        if (!mutation || !response.IsSuccessStatusCode) return response;

        Interlocked.Increment(ref counters.Acks);
        if (phase == "abort")
        {
            // A separate probe process exits here before the adapter can consume the ACK or settle.
            Console.WriteLine("ACK received; aborting the probe process before settlement.");
            Environment.Exit(42);
        }
        if (phase != "dispatch") return response;
        response.Dispose();
        throw new HttpRequestException("Injected loss of acknowledgement after the trusted HTTPS response.");
    }
}
