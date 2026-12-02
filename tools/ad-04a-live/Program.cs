using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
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
    private const string Key = "sales-probe";
    private static readonly DateOnly SaleDate = new(2026, 12, 2);
    private string _scenario = "fixture-admission";

    internal async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args.Length == 1 && args[0] is "dispatch" or "recover" or "race");
            Require(Required("AD04A_LIVE_FIXTURE") == "isolated-development-sql");
            var profile = ConnectionProfile.Create("AD04A fixture", Required("AD04A_LIVE_ORIGIN"));
            Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
            string tag = Required("AD04A_LIVE_TAG");
            Require(Regex.IsMatch(tag, @"\AAD04A-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
            string directory = Required("AD04A_LIVE_JOURNAL");
            Require(Path.IsPathFullyQualified(directory));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var token = timeout.Token;
            var state = new WireState();
            using var client = new SessionClient(cookies => new FaultHandler(state, StandardHandler(cookies)));
            var journal = new SqlitePendingOperationStore(directory);
            var service = Service(client, journal);
            var drafts = new SalesDrafts(new SqliteLocalDraftStore(directory));

            var session = await LoginAsync(client, profile, token);
            var scope = new DraftScope(PendingOperation.CanonicalOrigin(profile.Origin), profile.Name, session.Identity.UserId);

            if (args[0] == "dispatch")
                await DispatchAsync(client, session, service, journal, drafts, scope, state, tag, token);
            else if (args[0] == "recover")
                await RecoverAsync(client, session, service, journal, drafts, scope, state, tag, token);
            else
                await RaceAsync(client, session, service, journal, drafts, scope, state, directory, tag, token);
            await client.LogoutAsync(token);
            return 0;
        }
        catch (Exception error)
        {
            var kind = error switch
            {
                ClientApiException api => $"{api.Failure}/{api.HttpStatus}/{api.Code}",
                ProbeAssertion failed => $"assertion line {failed.Line}",
                _ => error.GetType().Name
            };
            Console.Error.WriteLine($"FAIL {_scenario} [{kind}]");
            return 1;
        }
    }

    private async Task DispatchAsync(SessionClient client, SessionSnapshot session, SalesDraftService service,
        SqlitePendingOperationStore journal, SalesDrafts drafts, DraftScope scope, WireState state, string tag, CancellationToken token)
    {
        _scenario = "create-duplicates-gift-and-decimal-precision";
        Require(await journal.ReadAsync(scope.Origin, token) is null && await drafts.ReadAsync(scope, Key, token) is null);
        int productId = Id("VPS04A_LIVE_PRODUCT_ID");
        var edit = new SalesEdit(SaleDate, Id("VPS04A_LIVE_CUSTOMER_ID"), Id("VPS04A_LIVE_WAREHOUSE_ID"),
            Id("VPS04A_LIVE_EMPLOYEE_ID"), tag + " create", "vi-VN",
            [NewLine(productId, "1,2500", "2,0000"), NewLine(productId, "0,0001", "0,5000"),
             NewLine(productId, "2,0000", "3,0000", isGift: true)]);
        var original = Committed(await service.SubmitAsync(session, Submission(edit), token));
        Require(original.Status == DocumentStatus.Draft && original.SaleNumber.StartsWith("SA", StringComparison.Ordinal)
            && original.Note == edit.Note && original.Lines.Select(line => line.SaleLineId).Distinct().Count() == 3
            && original.Lines.All(line => line.ProductId == productId)
            && original.Lines[1].Quantity == .0001m && original.Lines[1].LineAmount == .0001m
            && original.Lines[2].IsGift && original.Lines[2].LineAmount == 0m && original.TotalAmount == 2.5001m);
        Require((await client.GetSaleAsync(original.SaleId, token)).Version == original.Version);
        Pass();

        _scenario = "keyset-next-and-previous";
        var second = Committed(await service.SubmitAsync(session, Submission(edit with { Note = tag + " keyset", Lines = [edit.Lines[0]] }), token));
        var query = new SalesQuery(FromDate: SaleDate, ToDate: SaleDate, CustomerId: edit.CustomerId,
            Status: DocumentStatus.Draft, PageSize: 1);
        var firstPage = await client.ListSalesAsync(query, token);
        Require(firstPage.Items.Single().SaleId == second.SaleId && firstPage.NextQuery is not null);
        var nextPage = await client.ListSalesAsync(firstPage.NextQuery!, token);
        Require(nextPage.Items.Single().SaleId == original.SaleId && nextPage.PreviousQuery is not null);
        Require((await client.ListSalesAsync(nextPage.PreviousQuery!, token)).Items.Single().SaleId == second.SaleId);
        Pass();

        _scenario = "update-reorder-delete-retain-gift-and-reject-stale";
        var baseline = SalesEdit.FromServer(original, CultureInfo.GetCultureInfo("vi-VN"));
        var changed = baseline with { Note = tag + " update", Lines = [baseline.Lines[2], baseline.Lines[0],
            NewLine(productId, "0,5000", "2,0000")] };
        var updated = Committed(await service.SubmitAsync(session, Submission(changed), token));
        Require(updated.Version != original.Version && updated.Note == changed.Note && updated.TotalAmount == 3.5000m
            && updated.Lines[0].SaleLineId == original.Lines[2].SaleLineId && updated.Lines[0].IsGift
            && updated.Lines[1].SaleLineId == original.Lines[0].SaleLineId
            && updated.Lines.All(line => line.SaleLineId != original.Lines[1].SaleLineId));
        var stale = await service.SubmitAsync(session, Submission(changed), token);
        Require(stale.Recovery.Status == RecoveryStatus.AdmissionRejected &&
            stale.Errors.Any(error => error.Code == "SalesReceipt.ConcurrencyConflict") && state.Mutations == 3
            && await journal.ReadAsync(scope.Origin, token) is null);
        Pass();

        _scenario = "lost-update-ack-durable-snapshot-and-no-replay";
        var pendingEdit = SalesEdit.FromServer(updated, CultureInfo.GetCultureInfo("vi-VN")) with { Note = tag + " lost-ack" };
        var submission = Submission(pendingEdit);
        var reservation = new WriteReservation();
        state.DropNextAck = true;
        state.BeforeMutation = async (operation, ct) =>
        {
            var pendingBeforeWire = await journal.ReadAsync(scope.Origin, ct);
            var savedBeforeWire = await drafts.ReadAsync(scope, Key, ct);
            Require(pendingBeforeWire?.OperationId == operation && savedBeforeWire?.PendingIdentity == pendingBeforeWire
                && savedBeforeWire?.PendingSubmission?.OriginalVersion == updated.Version);
        };
        var lost = await service.SubmitAsync(session, submission, token, reservation: reservation,
            persistSubmission: async (pending, ct) => Require(await drafts.TrySaveAsync(scope, Key, null,
                pendingEdit with { PendingIdentity = pending, PendingSubmission = submission }, ct)));
        var durable = await journal.ReadAsync(scope.Origin, token);
        Require(lost.Recovery.Status == RecoveryStatus.PendingUnknown && state.Mutations == 4 && state.DroppedAcks == 1
            && durable is { Kind: "Sales.Update" } && durable.TargetId == updated.SaleId
            && durable.OperationId == reservation.ReservedOperationId);
        Require((await service.SubmitAsync(session, submission, token)).Recovery.Status == RecoveryStatus.PendingUnknown
            && state.Mutations == 4 && await journal.ReadAsync(scope.Origin, token) == durable);
        Console.WriteLine($"IDENTITY {durable!.OperationId:D} {durable.Fingerprint} {durable.TargetId}");
        Pass();
    }

    private async Task RecoverAsync(SessionClient client, SessionSnapshot writer, SalesDraftService service,
        SqlitePendingOperationStore journal, SalesDrafts drafts, DraftScope scope, WireState state, string tag, CancellationToken token)
    {
        _scenario = "restart-retains-snapshot-and-fences-other-actor";
        var local = await drafts.ReadAsync(scope, Key, token);
        var pending = await journal.ReadAsync(scope.Origin, token);
        Require(pending is { Protocol: "web5-resolution-v1", Kind: "Sales.Update", TargetId: > 0 }
            && local?.PendingIdentity == pending && local.PendingSubmission is not null);
        var submitted = local!.PendingSubmission!;
        await client.LogoutAsync(token);
        var other = await client.LoginAsync(writer.Profile, Reader, Required("VPS04A_LIVE_DENIED_PASSWORD"), token);
        Require(other.Identity.UserId != writer.Identity.UserId);
        Require((await service.CheckAsync(other, pending!, submitted, token)).Status == RecoveryStatus.DifferentActor
            && state.Resolutions == 0 && state.Mutations == 0 && await journal.ReadAsync(scope.Origin, token) == pending
            && await drafts.ReadAsync(scope with { ActorUserId = other.Identity.UserId }, Key, token) is null);
        await client.LogoutAsync(token);
        Pass();

        _scenario = "exact-committed-recovery-applies-original-result-without-resend";
        var session = await LoginAsync(client, writer.Profile, token);
        var recovered = await service.CheckAsync(session, pending!, submitted, token);
        var sale = recovered.Sale;
        Require(recovered.Status == RecoveryStatus.Committed && recovered.ResultId == pending!.TargetId && sale is not null
            && sale.Note == tag + " lost-ack" && sale.Version != local!.OriginalVersion
            && state.Resolutions == 1 && state.Mutations == 0 && await journal.ReadAsync(scope.Origin, token) is null);
        var current = await client.GetSaleAsync(sale!.SaleId, token);
        Require(current.Version == sale.Version && current.Lines.SequenceEqual(sale.Lines));
        var applied = SalesEdit.ApplyCommitted(local!, submitted, sale);
        Require(applied is not null && applied.PendingIdentity is null && applied.OriginalVersion == sale.Version);
        Require(await drafts.TrySaveAsync(scope, Key, local, applied, token));
        Console.WriteLine($"RECOVERED {sale.SaleId} {VersionHex(sale)} {string.Join(',', sale.Lines.Select(line => line.SaleLineId))}");
        Pass();
    }

    private async Task RaceAsync(SessionClient client, SessionSnapshot session, SalesDraftService service,
        SqlitePendingOperationStore journal, SalesDrafts drafts, DraftScope scope, WireState state,
        string directory, string tag, CancellationToken token)
    {
        _scenario = "stale-race-server-409-remains-unresolved-without-exact-terminal-proof";
        var restored = await drafts.ReadAsync(scope, Key, token);
        Require(restored?.SaleId is > 0 && restored.PendingIdentity is null && await journal.ReadAsync(scope.Origin, token) is null);
        using var remote = new SessionClient(StandardHandler);
        var remoteSession = await LoginAsync(remote, session.Profile, token);
        var remoteService = Service(remote, new SqlitePendingOperationStore(Path.Combine(directory, "other-device")));
        state.BeforeMutation = async (_, ct) =>
        {
            var winner = Committed(await remoteService.SubmitAsync(remoteSession,
                Submission(restored! with { Note = tag + " race-winner" }), ct));
            Require(winner.Version != restored!.OriginalVersion);
        };
        var loserSubmission = Submission(restored! with { Note = tag + " race-loser" });
        var loser = await service.SubmitAsync(session, loserSubmission, token);
        var pending = await journal.ReadAsync(scope.Origin, token);
        Require(loser.Recovery.Status == RecoveryStatus.PendingUnknown && state.Mutations == 1 && state.Conflicts == 1
            && loser.Errors.Any(error => error.Code == "SalesReceipt.ConcurrencyConflict") && pending?.TargetId == restored!.SaleId);
        var check = await service.CheckAsync(session, pending!, loserSubmission, token);
        Require(check.Status == RecoveryStatus.PendingUnknown && state.Mutations == 1
            && await journal.ReadAsync(scope.Origin, token) == pending);
        var current = await client.GetSaleAsync(restored!.SaleId!.Value, token);
        Require(current.Note == tag + " race-winner");
        Console.WriteLine($"WINNER {current.SaleId} {VersionHex(current)} {string.Join(',', current.Lines.Select(line => line.SaleLineId))}");
        Console.WriteLine($"RACE_IDENTITY {pending!.OperationId:D} {pending.Fingerprint} {pending.TargetId}");
        await remote.LogoutAsync(token);
        Pass();
    }

    private static string VersionHex(SaleDetail sale) => Convert.ToHexString(Convert.FromBase64String(sale.Version));

    private void Pass() => Console.WriteLine($"PASS {_scenario}");

    private static SaleDetail Committed(SalesWriteResult result)
    {
        if (result.Recovery.Status != RecoveryStatus.Committed)
            Console.Error.WriteLine($"OBSERVED {result.Recovery.Status} {string.Join(',', result.Errors.Select(error => error.Code))}");
        Require(result.Recovery.Status == RecoveryStatus.Committed && result.Recovery.Sale is not null);
        return result.Recovery.Sale!;
    }

    private static SalesSubmission Submission(SalesEdit edit)
    {
        Require(edit.Validate(out var submission).Count == 0 && submission is not null);
        return submission!;
    }

    private static SalesRawLine NewLine(int product, string qty, string price, bool isGift = false) =>
        new(Guid.NewGuid(), null, product, null, null, null, qty, price, isGift);

    private static Task<SessionSnapshot> LoginAsync(SessionClient client, ConnectionProfile profile, CancellationToken token) =>
        client.LoginAsync(profile, Writer, Required("VPS04A_LIVE_PASSWORD"), token);

    private static SalesDraftService Service(SessionClient client, SqlitePendingOperationStore journal) =>
        new(client, new WriteRecoveryCoordinator(client, journal, client, client, client));

    private static HttpClientHandler StandardHandler(CookieContainer cookies) =>
        new() { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false };

    private static int Id(string key) => int.Parse(Required(key), CultureInfo.InvariantCulture);

    private static string Required(string key) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } value ? value
            : throw new InvalidOperationException("Missing isolated fixture configuration.");

    private static void Require([DoesNotReturnIf(false)] bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertion(line);
    }
}

file sealed class ProbeAssertion(int line) : Exception
{
    internal int Line { get; } = line;
}

file sealed class WireState
{
    internal int Mutations { get; set; }
    internal int Resolutions { get; set; }
    internal int Conflicts { get; set; }
    internal int DroppedAcks { get; set; }
    internal bool DropNextAck { get; set; }
    internal Func<Guid, CancellationToken, Task>? BeforeMutation { get; set; }
}

file sealed class FaultHandler(WireState state, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        bool mutation = path.StartsWith("/api/v1/sales-receipts", StringComparison.Ordinal) && request.Method != HttpMethod.Get;
        if (mutation)
        {
            if (path.EndsWith("/post", StringComparison.Ordinal))
                throw new InvalidOperationException("The Sales draft probe cannot post.");
            state.Mutations++;
            if (state.BeforeMutation is { } before)
            {
                state.BeforeMutation = null;
                await before(Guid.Parse(request.Headers.GetValues("Idempotency-Key").Single()), cancellationToken);
            }
        }
        else if (request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal))
        {
            state.Resolutions++;
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (mutation && response.StatusCode == HttpStatusCode.Conflict)
            state.Conflicts++;
        if (!mutation || !response.IsSuccessStatusCode || !state.DropNextAck)
            return response;
        state.DropNextAck = false;
        state.DroppedAcks++;
        response.Dispose();
        throw new HttpRequestException("Injected lost acknowledgement after trusted HTTPS completed.");
    }
}
