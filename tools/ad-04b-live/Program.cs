using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;

return await new Probe().RunAsync(args);

file sealed class Probe
{
    private const string Writer = "vps04a_ci_writer";
    private const string Reader = "vps106a_ci_read";
    private const string Key = "sales-post-probe";
    private string _scenario = "fixture-admission";

    internal async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args is [ "dispatch" or "recover" or "faults" or "timeout" ]);
            Require(Required("AD04B_LIVE_FIXTURE") == "isolated-development-sql");
            var profile = ConnectionProfile.Create("AD04B fixture", Required("AD04B_LIVE_ORIGIN"));
            Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
            string tag = Required("AD04B_LIVE_TAG");
            Require(Regex.IsMatch(tag, @"\AAD04B-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
            string directory = Required("AD04B_LIVE_JOURNAL");
            Require(Path.IsPathFullyQualified(directory));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var token = timeout.Token;
            var wire = new WireState();
            using var client = new SessionClient(cookies => new FaultHandler(wire, new HttpClientHandler
            {
                CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false,
            }), args[0] == "timeout" ? TimeSpan.FromSeconds(2) : null);
            var storage = new PostStorage(directory);
            var session = await client.LoginAsync(profile, Writer, Required("AD04B_LIVE_PASSWORD"), token);
            var scope = new DraftScope(PendingOperation.CanonicalOrigin(profile.Origin), profile.Name, session.Identity.UserId);
            switch (args[0])
            {
                case "dispatch":
                    await DispatchAsync(client, session, storage, scope, wire, tag, token);
                    break;
                case "recover":
                    await RecoverAsync(client, session, storage, scope, wire, tag, token);
                    break;
                case "faults":
                    await FaultsAsync(client, session, scope, wire, directory, tag, token);
                    break;
                case "timeout":
                    await TimeoutAsync(client, session, scope, wire, directory, tag, token);
                    break;
            }
            await client.LogoutAsync(token);
            return 0;
        }
        catch (Exception error)
        {
            var kind = error switch
            {
                ClientApiException api => $"{api.Failure}/{api.HttpStatus}/{api.Code}",
                ProbeAssertion failed => $"assertion line {failed.Line}",
                _ => error.GetType().Name,
            };
            Console.Error.WriteLine($"FAIL {_scenario} [{kind}]");
            return 1;
        }
    }

    private async Task DispatchAsync(SessionClient client, SessionSnapshot session, PostStorage storage,
        DraftScope scope, WireState wire, string tag, CancellationToken token)
    {
        var (journal, drafts) = (storage.Journal, storage.Drafts);
        _scenario = "reject-stale-rowversion-before-post";
        Require(await journal.ReadAsync(scope.Origin, token) is null && await drafts.ReadAsync(scope, Key, token) is null);
        var sale = await CreateAsync(client, session, journal, tag + " posted", token);
        var post = storage.Service(client);
        var staleDraft = Capture(scope, sale with { Version = "AAAAAAAAAAA=" });
        var stale = await post.SubmitAsync(session, sale.SaleId, "AAAAAAAAAAA=", token, draft: staleDraft);
        Require(stale.Recovery.Status == RecoveryStatus.AdmissionRejected && staleDraft.Saved is null &&
            stale.Errors.Any(error => error.Code == "SalesReceipt.ConcurrencyConflict") &&
            wire.PostAttempts == 0 && await journal.ReadAsync(scope.Origin, token) is null &&
            await drafts.ReadAsync(scope, Key, token) is null);
        Pass();

        _scenario = "persist-exact-post-and-drop-successful-https-ack";
        var postDraft = Capture(scope, sale);
        wire.BeforePost = async (operation, ct) =>
        {
            var pending = await journal.ReadAsync(scope.Origin, ct);
            var local = await drafts.ReadAsync(scope, Key, ct);
            Require(pending?.OperationId == operation && pending.Kind == "Sales.Post" &&
                local?.PendingIdentity == pending && local.OriginalVersion == sale.Version && local.PendingSubmission is null);
        };
        wire.Fault = PostFault.DropSuccessAck;
        var lost = await post.SubmitAsync(session, sale.SaleId, sale.Version, token, draft: postDraft);
        var durable = await journal.ReadAsync(scope.Origin, token);
        Require(lost.Recovery.Status == RecoveryStatus.PendingUnknown && wire.PostAttempts == 1 &&
            wire.NetworkPosts == 1 && wire.DroppedAcks == 1 &&
            durable is { Kind: "Sales.Post" } && durable.TargetId == sale.SaleId && postDraft.Saved?.PendingIdentity == durable);
        PrintIdentity("POST", durable);
        Pass();

        _scenario = "same-origin-fence-blocks-second-explicit-post";
        var duplicate = Capture(scope, sale);
        Require((await post.SubmitAsync(session, sale.SaleId, sale.Version, token, draft: duplicate)).Recovery.Status ==
            RecoveryStatus.PendingUnknown && duplicate.Saved is null && wire.NetworkPosts == 1 &&
            await journal.ReadAsync(scope.Origin, token) == durable &&
            (await drafts.ReadAsync(scope, Key, token))?.PendingIdentity == durable);
        Pass();
    }

    private async Task RecoverAsync(SessionClient client, SessionSnapshot writer, PostStorage storage,
        DraftScope scope, WireState wire, string tag, CancellationToken token)
    {
        var (journal, drafts) = (storage.Journal, storage.Drafts);
        _scenario = "restart-fences-other-actor-and-protects-local-correlation";
        var local = await drafts.ReadAsync(scope, Key, token);
        var pending = await journal.ReadAsync(scope.Origin, token);
        Require(pending is { Protocol: "web5-resolution-v1", Kind: "Sales.Post", TargetId: > 0 } &&
            local?.PendingIdentity == pending && local.PendingSubmission is null);
        var post = storage.Service(client);
        var postDraft = new SalesPostDraft(scope, Key, local, local);
        await client.LogoutAsync(token);
        var other = await client.LoginAsync(writer.Profile, Reader, Required("AD04B_LIVE_DENIED_PASSWORD"), token);
        Require(other.Identity.UserId != writer.Identity.UserId);
        Require((await post.CheckAsync(other, pending, local.OriginalVersion!, token, draft: postDraft)).Status == RecoveryStatus.DifferentActor &&
            wire.Resolutions == 0 && wire.PostAttempts == 0 && await journal.ReadAsync(scope.Origin, token) == pending &&
            await drafts.ReadAsync(scope with { ActorUserId = other.Identity.UserId }, Key, token) is null);
        var otherScope = scope with { ActorUserId = other.Identity.UserId };
        var otherDraft = new SalesPostDraft(otherScope, Key, local with { PendingIdentity = null }, null);
        var denied = await post.SubmitAsync(other, pending.TargetId.Value, local.OriginalVersion!, token, draft: otherDraft);
        Require(denied.Recovery.Status == RecoveryStatus.AdmissionRejected && wire.PostAttempts == 0 &&
            denied.Errors.Any(error => error.Code == "MissingPermission") && otherDraft.Saved is null);
        await client.LogoutAsync(token);
        Pass();

        _scenario = "wrong-epoch-protected-resolution-retains-pending";
        var session = await client.LoginAsync(writer.Profile, Writer, Required("AD04B_LIVE_PASSWORD"), token);
        wire.ResolutionFault = ResolutionFault.WrongEpoch;
        Require((await post.CheckAsync(session, pending, local.OriginalVersion!, token, draft: postDraft)).Status == RecoveryStatus.PendingUnknown &&
            wire.LastResolutionStatus == HttpStatusCode.Conflict && wire.Resolutions == 1 &&
            wire.PostAttempts == 0 && await journal.ReadAsync(scope.Origin, token) == pending);
        Pass();

        _scenario = "exact-post-recovery-returns-server-cost-without-resend";
        var recovered = await post.CheckAsync(session, pending, local.OriginalVersion!, token, draft: postDraft);
        Require(recovered.Status == RecoveryStatus.Committed && recovered.SalesPost is { SaleId: > 0 } &&
            recovered.SalesPost.SaleId == pending.TargetId &&
            recovered.SalesPost.Version != local.OriginalVersion && wire.Resolutions == 2 &&
            wire.PostAttempts == 0 && await journal.ReadAsync(scope.Origin, token) is null);
        var posted = await drafts.ReadAsync(scope, Key, token);
        Require(postDraft.Saved is { IsPosted: true, PendingIdentity: null } &&
            posted is { IsPosted: true, PendingIdentity: null } && posted.SaleId == recovered.SalesPost.SaleId &&
            posted.OriginalVersion == recovered.SalesPost.Version);
        var sale = await client.GetSaleAsync(recovered.SalesPost.SaleId, token);
        Require(sale.Status == DocumentStatus.Posted && sale.Version == recovered.SalesPost.Version &&
            sale.Note == tag + " posted" && sale.TotalAmount == 14m && sale.TotalCost == 7.5m && sale.GrossProfit == 6.5m &&
            sale.Lines.Select(line => line.PostedUnitCost).SequenceEqual([2.5m, 2.5m]) &&
            sale.Lines.Select(line => line.CostAmount).SequenceEqual([5m, 2.5m]) &&
            sale.Lines[1].IsGift && sale.Lines[1].LineAmount == 0m);
        var historicalDraft = new SalesPostDraft(scope, Key, local, local);
        var exactAgain = await post.CheckAsync(session, pending, local.OriginalVersion!, token, draft: historicalDraft);
        Require(exactAgain.Status == RecoveryStatus.Committed && exactAgain.SalesPost == recovered.SalesPost &&
            historicalDraft.Saved is null && wire.Resolutions == 3 && wire.PostAttempts == 0);
        Console.WriteLine($"POSTED {sale.SaleId} {Convert.ToHexString(Convert.FromBase64String(sale.Version))} {string.Join(',', sale.Lines.Select(line => line.SaleLineId))}");
        Pass();
    }

    private async Task FaultsAsync(SessionClient client, SessionSnapshot session, DraftScope scope, WireState wire,
        string directory, string tag, CancellationToken token)
    {
        _scenario = "paired-persistence-failure-rolls-back-reservation-and-stops-dispatch";
        string faultDirectory = Path.Combine(directory, "failures");
        var storage = new PostStorage(faultDirectory);
        var journal = storage.Journal;
        var sale = await CreateAsync(client, session, journal, tag + " before-wire", token);
        var post = storage.Service(client);
        Require(await storage.Drafts.ReadAsync(scope, Key, token) is null);
        await SetDraftWriteFaultAsync(faultDirectory, enabled: true, token);
        var failedDraft = Capture(scope, sale);
        var failed = await post.SubmitAsync(session, sale.SaleId, sale.Version, token, draft: failedDraft);
        Require(failed.Recovery.Status == RecoveryStatus.StorageUnavailable && wire.PostAttempts == 0 &&
            failedDraft.Saved is null && await journal.ReadAsync(scope.Origin, token) is null &&
            await storage.Drafts.ReadAsync(scope, Key, token) is null);
        await SetDraftWriteFaultAsync(faultDirectory, enabled: false, token);
        Pass();

        _scenario = "no-network-dispatch-missing-resolution-retains-pending";
        wire.Fault = PostFault.StopBeforeNetwork;
        var stopped = await post.SubmitAsync(session, sale.SaleId, sale.Version, token, draft: Capture(scope, sale));
        var beforeWire = await journal.ReadAsync(scope.Origin, token);
        Require(stopped.Recovery.Status == RecoveryStatus.PendingUnknown && beforeWire is not null && wire.NetworkPosts == 0);
        var pendingDraft = await ReadPendingDraftAsync(storage, scope, beforeWire, token);
        Require((await post.CheckAsync(session, beforeWire, sale.Version, token, draft: pendingDraft)).Status ==
            RecoveryStatus.PendingUnknown && wire.NetworkPosts == 0 && await journal.ReadAsync(scope.Origin, token) == beforeWire);
        PrintIdentity("BEFORE_WIRE", beforeWire);
        Pass();

        _scenario = "server-stock-rule-rejection-retains-exact-pending";
        var stockStorage = new PostStorage(Path.Combine(directory, "stock-rejection"));
        var oversold = await CreateAsync(client, session, stockStorage.Journal, tag + " insufficient", token, quantity: 100);
        var stockPost = stockStorage.Service(client);
        var refused = await stockPost.SubmitAsync(session, oversold.SaleId, oversold.Version, token, draft: Capture(scope, oversold));
        var rejected = await stockStorage.Journal.ReadAsync(scope.Origin, token);
        Require(refused.Recovery.Status == RecoveryStatus.PendingUnknown && rejected?.TargetId == oversold.SaleId &&
            refused.Errors.Select(error => error.Code).SequenceEqual(["ValidationError", "SalesReceipt.InsufficientStock"]) && wire.NetworkPosts == 1 &&
            wire.LastNetworkPostStatus == HttpStatusCode.BadRequest);
        var stockDraft = await ReadPendingDraftAsync(stockStorage, scope, rejected, token);
        Require((await stockPost.CheckAsync(session, rejected, oversold.Version, token, draft: stockDraft)).Status == RecoveryStatus.PendingUnknown &&
            wire.NetworkPosts == 1 && await stockStorage.Journal.ReadAsync(scope.Origin, token) == rejected &&
            (await client.GetSaleAsync(oversold.SaleId, token)).Status == DocumentStatus.Draft);
        PrintIdentity("INSUFFICIENT", rejected);
        Pass();

        _scenario = "unauthorized-post-is-never-replayed-after-recovery-refresh";
        var authStorage = new PostStorage(Path.Combine(directory, "unauthorized"));
        var authSale = await CreateAsync(client, session, authStorage.Journal, tag + " unauthorized", token);
        var authPost = authStorage.Service(client);
        wire.Fault = PostFault.RemoveBearer;
        int networkBefore = wire.NetworkPosts;
        int refreshBefore = wire.Refreshes;
        var unauthorized = await authPost.SubmitAsync(session, authSale.SaleId, authSale.Version, token, draft: Capture(scope, authSale));
        var uncertainAuth = await authStorage.Journal.ReadAsync(scope.Origin, token);
        Require(unauthorized.Recovery.Status == RecoveryStatus.PendingUnknown && uncertainAuth is not null &&
            unauthorized.Errors.Any(error => error.Code == "Auth.Unauthorized") &&
            wire.LastNetworkPostStatus == HttpStatusCode.Unauthorized && wire.NetworkPosts == networkBefore + 1 &&
            wire.Refreshes == refreshBefore);
        wire.ResolutionFault = ResolutionFault.RemoveBearer;
        var authDraft = await ReadPendingDraftAsync(authStorage, scope, uncertainAuth, token);
        Require((await authPost.CheckAsync(session, uncertainAuth, authSale.Version, token, draft: authDraft)).Status ==
            RecoveryStatus.PendingUnknown &&
            wire.Refreshes == refreshBefore + 1 && wire.NetworkPosts == networkBefore + 1 &&
            await authStorage.Journal.ReadAsync(scope.Origin, token) == uncertainAuth);
        PrintIdentity("UNAUTHORIZED", uncertainAuth);
        Pass();
    }

    private async Task TimeoutAsync(SessionClient client, SessionSnapshot session, DraftScope scope, WireState wire,
        string directory, string tag, CancellationToken token)
    {
        _scenario = "deadline-during-real-post-keeps-slot-and-does-not-replay";
        var storage = new PostStorage(Path.Combine(directory, "post-timeout"));
        var sale = await CreateAsync(client, session, storage.Journal, tag + " timeout", token);
        var post = storage.Service(client);
        var result = await post.SubmitAsync(session, sale.SaleId, sale.Version, token, draft: Capture(scope, sale));
        var pending = await storage.Journal.ReadAsync(scope.Origin, token);
        Require(result.Recovery.Status == RecoveryStatus.PendingUnknown && pending?.TargetId == sale.SaleId &&
            wire.PostAttempts == 1 && wire.NetworkPosts == 1 && wire.CanceledNetworkPosts == 1 &&
            wire.LastNetworkPostStatus is null);
        var pendingDraft = await ReadPendingDraftAsync(storage, scope, pending, token);
        Require((await post.CheckAsync(session, pending, sale.Version, token, draft: pendingDraft)).Status ==
            RecoveryStatus.PendingUnknown && wire.NetworkPosts == 1 && await storage.Journal.ReadAsync(scope.Origin, token) == pending);
        PrintIdentity("TIMEOUT", pending);
        Pass();
    }

    private static SalesPostDraft Capture(DraftScope scope, SaleDetail sale) =>
        new(scope, Key, SalesEdit.FromServer(sale, CultureInfo.GetCultureInfo("vi-VN")), null);

    private static async Task<SalesPostDraft> ReadPendingDraftAsync(PostStorage storage, DraftScope scope,
        PendingOperation expected, CancellationToken token)
    {
        var snapshot = await storage.Drafts.ReadAsync(scope, Key, token);
        Require(snapshot is not null && snapshot.PendingIdentity == expected && snapshot.PendingSubmission is null);
        return new SalesPostDraft(scope, Key, snapshot, snapshot);
    }

    private static async Task SetDraftWriteFaultAsync(string directory, bool enabled, CancellationToken token)
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "drafts.sqlite3"),
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        };
        await using var connection = new SqliteConnection(settings.ConnectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = enabled
            ? """
                CREATE TRIGGER probe_abort_sales_draft_write BEFORE INSERT ON local_drafts
                BEGIN
                    SELECT RAISE(ABORT, 'AD-04B probe fault');
                END
                """
            : "DROP TRIGGER probe_abort_sales_draft_write";
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task<SaleDetail> CreateAsync(SessionClient client, SessionSnapshot session,
        SqlitePendingOperationStore journal, string note, CancellationToken token, decimal quantity = 2)
    {
        var product = Id("VPS04A_LIVE_PRODUCT_ID");
        var submission = new SalesSubmission(new DateOnly(2026, 12, 2), Id("VPS04A_LIVE_CUSTOMER_ID"),
            Id("VPS04A_LIVE_WAREHOUSE_ID"), Id("VPS04A_LIVE_EMPLOYEE_ID"), note,
            [new(Guid.NewGuid(), null, product, quantity, 7m, false), new(Guid.NewGuid(), null, product, 1m, 123m, true)]);
        var result = await new SalesDraftService(client, Coordinator(client, journal)).SubmitAsync(session, submission, token);
        Require(result.Recovery.Status == RecoveryStatus.Committed && result.Recovery.Sale is not null);
        return result.Recovery.Sale;
    }

    private static void PrintIdentity(string kind, PendingOperation identity) =>
        Console.WriteLine($"{kind} {identity.OperationId:D} {identity.Fingerprint} {identity.TargetId}");

    private static WriteRecoveryCoordinator Coordinator(SessionClient client, SqlitePendingOperationStore journal) =>
        new(client, journal, client, client, client);

    private sealed class PostStorage(string directory)
    {
        private readonly SqliteLocalDraftStore _draftStore = new(directory);
        internal SqlitePendingOperationStore Journal { get; } = new(directory);
        internal SalesDrafts Drafts => new(_draftStore);

        internal SalesPostService Service(SessionClient client) =>
            new(client, Coordinator(client, Journal), new SqliteSalesPostDraftStore(Journal, _draftStore));
    }

    private void Pass() => Console.WriteLine($"PASS {_scenario}");

    private static int Id(string key) => int.Parse(Required(key), CultureInfo.InvariantCulture);

    private static string Required(string key) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } value ? value
            : throw new InvalidOperationException("Missing isolated fixture configuration.");

    public static void Require([DoesNotReturnIf(false)] bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertion(line);
    }
}

file sealed class ProbeAssertion(int line) : Exception
{
    internal int Line { get; } = line;
}

file enum PostFault { None, DropSuccessAck, StopBeforeNetwork, RemoveBearer }
file enum ResolutionFault { None, WrongEpoch, RemoveBearer }

file sealed class WireState
{
    internal int PostAttempts { get; set; }
    internal int NetworkPosts { get; set; }
    internal int Resolutions { get; set; }
    internal int DroppedAcks { get; set; }
    internal int CanceledNetworkPosts { get; set; }
    internal int Refreshes { get; set; }
    internal HttpStatusCode? LastResolutionStatus { get; set; }
    internal ResolutionFault ResolutionFault { get; set; }
    internal HttpStatusCode? LastNetworkPostStatus { get; set; }
    internal PostFault Fault { get; set; }
    internal Func<Guid, CancellationToken, Task>? BeforePost { get; set; }
}

file sealed class FaultHandler(WireState state, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        if (path == "/api/v1/auth/refresh")
            state.Refreshes++;
        if (request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal))
        {
            state.Resolutions++;
            var resolutionFault = state.ResolutionFault;
            state.ResolutionFault = ResolutionFault.None;
            if (resolutionFault == ResolutionFault.WrongEpoch)
            {
                request.Headers.Remove("X-MyDmsVn-Deployment-Epoch");
                request.Headers.Add("X-MyDmsVn-Deployment-Epoch", Guid.NewGuid().ToString("D"));
            }
            else if (resolutionFault == ResolutionFault.RemoveBearer)
                request.Headers.Authorization = null;
            var resolution = await base.SendAsync(request, cancellationToken);
            state.LastResolutionStatus = resolution.StatusCode;
            return resolution;
        }
        if (request.Method != HttpMethod.Post || !path.StartsWith("/api/v1/sales-receipts/", StringComparison.Ordinal) ||
            !path.EndsWith("/post", StringComparison.Ordinal))
            return await base.SendAsync(request, cancellationToken);

        state.PostAttempts++;
        if (state.BeforePost is { } before)
            await before(Guid.Parse(request.Headers.GetValues("Idempotency-Key").Single()), cancellationToken);

        var fault = state.Fault;
        state.Fault = PostFault.None;
        if (fault == PostFault.StopBeforeNetwork)
            throw new HttpRequestException("Injected disconnect before forwarding to HTTPS.");

        if (fault == PostFault.RemoveBearer)
            request.Headers.Authorization = null;

        state.NetworkPosts++;
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            state.CanceledNetworkPosts++;
            throw;
        }
        state.LastNetworkPostStatus = response.StatusCode;
        if (fault != PostFault.DropSuccessAck || !response.IsSuccessStatusCode)
            return response;
        state.DroppedAcks++;
        response.Dispose();
        throw new HttpRequestException("Injected loss of an ACK after successful trusted HTTPS.");
    }
}
