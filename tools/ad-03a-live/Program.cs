using System.Net;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.PendingOperations;

const string writerName = "vps04a_ci_writer";
const string readerName = "vps106a_ci_read";
const string revocableWriterName = "vps106a_ci_write";
const string updatedName = "AD-03A updated";
const string raceWinnerName = "AD-03A race winner";
var phase = args.Length == 1 ? args[0] : "";
var scenario = "fixture-admission";
try
{
    Require(phase is "dispatch" or "recover" or "permission");
    Require(Required("AD03A_LIVE_FIXTURE") == "isolated-development-sql");
    var profile = ConnectionProfile.Create("fixture", Required("AD03A_LIVE_ORIGIN"));
    Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
    var code = Required("AD03A_LIVE_PRODUCT_CODE");
    Require(Regex.IsMatch(code, @"\AAD03A-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
    var journalPath = Required("AD03A_LIVE_JOURNAL");
    Require(Path.IsPathFullyQualified(journalPath));
    var journal = new SqlitePendingOperationStore(journalPath);
    var counters = new WireCounters();
    using var client = new SessionClient(cookies => new FaultHandler(counters, StandardHandler(cookies)));
    var coordinator = new WriteRecoveryCoordinator(client, journal, client, client, client);
    var catalog = new ProductCatalog(client, coordinator);
    var origin = PendingOperation.CanonicalOrigin(profile.Origin);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    var token = timeout.Token;

    if (phase == "permission")
    {
        scenario = "revoked-write-permission-refused-under-original-session-without-dispatch";
        var actor = await client.LoginAsync(profile, revocableWriterName, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
        var opened = await client.ListProductsAsync(new CatalogQuery(code, IncludeInactive: true), token);
        Require(opened.Items.Count == 0 && (await catalog.GetWriteAvailabilityAsync(actor, token)).Create
            == WriteCapabilityAssessment.Supported);
        var signalPath = Path.Combine(journalPath, "permission.revoked");
        Require(!File.Exists(signalPath) && await journal.ReadAsync(origin, token) is null);
        Console.WriteLine("READY revoke Catalog.Products.Write for the synthetic writer in this SQL fixture.");
        while (!File.Exists(signalPath))
            await Task.Delay(200, token);
        var denied = await catalog.SubmitAsync(actor, new(ProductWriteAction.Create, null, code, "AD-03A unauthorized", "kg", true), token);
        Require(denied.Recovery.Status == RecoveryStatus.AdmissionRejected
            && denied.Errors.Any(error => error.Code == nameof(WriteCapabilityAssessment.MissingPermission))
            && counters.Mutations == 0 && await journal.ReadAsync(origin, token) is null);
        Pass(scenario);
    }
    else if (phase == "dispatch")
    {
        var writer = await client.LoginAsync(profile, writerName, Required("VPS04A_LIVE_PASSWORD"), token);
        scenario = "create-product-with-master-write-and-read-exact-detail";
        Require((await catalog.CheckAsync(writer, token)).Status == RecoveryStatus.Clear);
        var create = await catalog.SubmitAsync(writer, new(ProductWriteAction.Create, null, code, "AD-03A created", "kg", true), token);
        Require(create.Recovery is { Status: RecoveryStatus.Committed, ResultId: > 0 } && counters.Mutations == 1);
        var id = checked((int)create.Recovery.ResultId!.Value);
        var original = await client.GetProductAsync(id, token);
        Require(original is { Name: "AD-03A created", Unit: "kg", IsActive: true, RowVersion: not null } && original.Code == code);
        Pass(scenario);

        scenario = "search-page-and-lookup-agree-on-created-product";
        var page = await client.ListProductsAsync(new CatalogQuery(code, PageSize: 1), token);
        Require(page.PageNumber == 1 && page.PageSize == 1 && page.TotalCount == 1
            && page.Items.Single() == original);
        var lookup = await client.LookupAsync(CatalogKind.Products, new LookupQuery(code, 1), token);
        Require(lookup.Single().Id == id && lookup[0].Code == code);
        Pass(scenario);

        scenario = "update-with-original-rowversion-and-refuse-second-editor-stale-before-dispatch";
        var update = await catalog.SubmitAsync(writer, new(ProductWriteAction.Update, original, code, updatedName, "box", true), token);
        Require(update.Recovery is { Status: RecoveryStatus.Committed } && update.Recovery.ResultId == id
            && counters.Mutations == 2);
        var updated = await client.GetProductAsync(id, token);
        Require(updated.Name == updatedName && updated.Unit == "box" && updated.RowVersion != original.RowVersion);
        var stale = await catalog.SubmitAsync(writer, new(ProductWriteAction.Update, original, code, "AD-03A stale", "kg", true), token);
        Require(stale.Recovery.Status == RecoveryStatus.AdmissionRejected && stale.Current == updated
            && counters.Mutations == 2 && await journal.ReadAsync(origin, token) is null);
        Pass(scenario);

        scenario = "concurrent-remote-editor-wins-after-local-admission-before-http-mutation";
        // A second device has its own durable fence. The first process pauses before sending its
        // admitted request, so a real backend write advances the token at the validation boundary.
        using var remote = new SessionClient(StandardHandler);
        var remoteStore = new SqlitePendingOperationStore(Path.Combine(journalPath, "remote-fixture-device"));
        var remoteCoordinator = new WriteRecoveryCoordinator(remote, remoteStore, remote, remote, remote);
        var remoteCatalog = new ProductCatalog(remote, remoteCoordinator);
        var remoteWriter = await remote.LoginAsync(profile, writerName, Required("VPS04A_LIVE_PASSWORD"), token);
        counters.BeforeMutation = async requestToken =>
        {
            var remoteResult = await remoteCatalog.SubmitAsync(remoteWriter,
                new(ProductWriteAction.Update, updated, code, raceWinnerName, "box", true), requestToken);
            Require(remoteResult.Recovery is { Status: RecoveryStatus.Committed } && remoteResult.Recovery.ResultId == id);
        };
        var race = await catalog.SubmitAsync(writer, new(ProductWriteAction.Update, updated, code, "AD-03A race loser", "box", true), token);
        Require(counters.Mutations == 3 && counters.Conflicts == 1);
        var review = race.Recovery.Status == RecoveryStatus.CertifiedNotExecuted
            ? race.Recovery : await catalog.CheckAsync(writer, token);
        Require(review.Status == RecoveryStatus.CertifiedNotExecuted
            && await journal.ReadAsync(origin, token) is { Kind: "Catalog.products.Update", TargetId: not null });
        var winner = await client.GetProductAsync(id, token);
        Require(winner.Name == raceWinnerName && winner.RowVersion != updated.RowVersion);
        Require((await catalog.ConfirmNotExecutedAsync(writer, review, token)).Status == RecoveryStatus.ClearedForNewIntent
            && counters.Mutations == 3 && await journal.ReadAsync(origin, token) is null);
        await remote.LogoutAsync(token);
        Pass(scenario);

        scenario = "set-active-commits-but-lost-ack-retains-one-durable-intent";
        counters.DropNextAck = true;
        var inactive = await catalog.SubmitAsync(writer, new(ProductWriteAction.SetActive, winner, code, winner.Name, winner.Unit, false), token);
        Require(inactive.Recovery.Status == RecoveryStatus.PendingUnknown && counters.Mutations == 4 && counters.DroppedAcks == 1);
        var pending = await journal.ReadAsync(origin, token);
        Require(pending is { Kind: "Catalog.products.SetActive", Protocol: "master-write-v1" } && pending.TargetId == id);
        var duplicate = await catalog.SubmitAsync(writer, new(ProductWriteAction.SetActive, winner, code, winner.Name, winner.Unit, false), token);
        Require(duplicate.Recovery.Status == RecoveryStatus.PendingUnknown
            && counters.Mutations == 4 && await journal.ReadAsync(origin, token) == pending);
        Pass(scenario);
    }
    else
    {
        var pending = await journal.ReadAsync(origin, token) ?? throw new InvalidOperationException("Expected a persisted test intent.");
        Require(pending is { Kind: "Catalog.products.SetActive", Protocol: "master-write-v1", TargetId: > 0 });
        var id = checked((int)pending.TargetId!.Value);
        var alias = ConnectionProfile.Create("same fixture alternate profile", profile.Origin.AbsoluteUri);

        scenario = "other-actor-holds-origin-fence-without-resolution-or-dispatch";
        var reader = await client.LoginAsync(alias, readerName, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
        var read = await client.GetProductAsync(id, token);
        Require(read.Code == code && !read.IsActive && read.Name == raceWinnerName);
        Require((await catalog.CheckAsync(reader, token)).Status == RecoveryStatus.DifferentActor
            && counters.Resolutions == 0 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) == pending);
        await client.LogoutAsync(token);
        Pass(scenario);

        scenario = "original-actor-reopens-and-resolves-exact-commit-with-authorized-readback-and-zero-resend";
        var writer = await client.LoginAsync(alias, writerName, Required("VPS04A_LIVE_PASSWORD"), token);
        var resolution = await catalog.CheckAsync(writer, token);
        Require(resolution is { Status: RecoveryStatus.Committed } && resolution.ResultId == id
            && counters.Resolutions == 1 && counters.Mutations == 0 && await journal.ReadAsync(origin, token) is null);
        var recovered = await client.GetProductAsync(id, token);
        Require(recovered == read
            && (await client.ListProductsAsync(new CatalogQuery(code, IncludeInactive: true), token)).Items.Single() == recovered
            && (await client.ListProductsAsync(new CatalogQuery(code), token)).Items.Count == 0);
        Pass(scenario);

        scenario = "read-authorized-actor-without-write-is-refused-before-dispatch";
        await client.LogoutAsync(token);
        var actor = await client.LoginAsync(alias, readerName, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
        var denied = await catalog.SubmitAsync(actor,
            new(ProductWriteAction.Update, recovered, code, "AD-03A unauthorized", "box", false), token);
        Require(denied.Recovery.Status == RecoveryStatus.AdmissionRejected && counters.Mutations == 0
            && await journal.ReadAsync(origin, token) is null);
        Pass(scenario);
    }

    await client.LogoutAsync(token);
    return 0;
}
catch (Exception error)
{
    var kind = error is ClientApiException api ? $"{api.Failure}/{api.HttpStatus}" : error.GetType().Name;
    Console.Error.WriteLine($"FAIL {scenario} [{kind}]");
    return 1;
}

static HttpClientHandler StandardHandler(CookieContainer cookies) =>
    new() { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false };
static string Required(string key) =>
    Environment.GetEnvironmentVariable(key) is { Length: > 0 } value ? value
        : throw new InvalidOperationException("Missing isolated fixture configuration.");
static void Require(bool condition)
{
    if (!condition) throw new InvalidOperationException("Unexpected fixture result.");
}
static void Pass(string scenario) => Console.WriteLine($"PASS {scenario}");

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
            && (path == "/api/v1/catalog/products" || path.StartsWith("/api/v1/catalog/products/", StringComparison.Ordinal));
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
