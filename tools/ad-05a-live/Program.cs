using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;

return await new Probe().RunAsync(args);

file sealed class Probe
{
    private const string Key = "receipt:live-probe";
    private string _scenario = "fixture-admission";

    internal async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args is ["dispatch" or "recover"]);
            Require(Required("AD05A_LIVE_FIXTURE") == "isolated-development-sql");
            var profile = ConnectionProfile.Create("AD05A fixture", Required("AD05A_LIVE_ORIGIN"));
            Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
            string tag = Required("AD05A_LIVE_TAG");
            Require(Regex.IsMatch(tag, @"\AAD05A-[A-F0-9]{10}\z", RegexOptions.CultureInvariant));
            string directory = Required("AD05A_LIVE_JOURNAL");
            Require(Path.IsPathFullyQualified(directory));
            Directory.CreateDirectory(directory);
            var rawDrafts = new SqliteLocalDraftStore(directory);
            var drafts = new ReceiptDrafts(rawDrafts);
            var journal = new SqlitePendingOperationStore(directory);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var ct = timeout.Token;
            var wire = new ReceiptWire();
            using var client = new SessionClient(cookies => new FaultHandler(wire,
                new HttpClientHandler { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false }));
            var session = await client.LoginAsync(profile, "vps04a_ci_writer", Required("AD05A_LIVE_PASSWORD"), ct);
            var scope = new DraftScope(PendingOperation.CanonicalOrigin(profile.Origin), profile.Name, session.Identity.UserId);
            var service = new ReceiptWriteService(client, new(client, journal, client, client, client),
                new SqliteReceiptDraftWriteStore(journal, rawDrafts));

            if (args[0] == "dispatch")
            {
                Require(await drafts.ReadAsync(scope, Key, ct) is null && await journal.ReadAsync(scope.Origin, ct) is null);
                wire.BeforeWrite = async (operation, token) =>
                {
                    var identity = await journal.ReadAsync(scope.Origin, token);
                    var local = await drafts.ReadAsync(scope, Key, token);
                    Require(identity?.OperationId == operation && local?.PendingIdentity == identity);
                    wire.LastIdentity = identity;
                };
                await DispatchAsync(client, session, service, drafts, journal, scope, wire, tag, ct);
            }
            else
            {
                await RecoverAsync(client, session, service, drafts, journal, scope, wire, tag, ct);
            }
            await client.LogoutAsync(ct);
            return 0;
        }
        catch (Exception error)
        {
            string kind = error switch
            {
                ClientApiException api => $"{api.Failure}/{api.HttpStatus}/{api.Code}",
                ProbeAssertion failed => $"assertion line {failed.Line}",
                _ => error.GetType().Name,
            };
            Console.Error.WriteLine($"FAIL {_scenario} [{kind}]");
            return 1;
        }
    }

    private async Task DispatchAsync(SessionClient client, SessionSnapshot session, ReceiptWriteService service,
        ReceiptDrafts drafts, SqlitePendingOperationStore journal, DraftScope scope, ReceiptWire wire, string tag, CancellationToken ct)
    {
        int product = Id("VPS04A_LIVE_PRODUCT_ID");
        int warehouse = Id("VPS04A_LIVE_WAREHOUSE_ID");
        int employee = Id("VPS04A_LIVE_EMPLOYEE_ID");
        var line = new ReceiptRawLine(Guid.NewGuid(), null, product, null, null, null, "1,0001", "2,5000");
        var input = new ReceiptEdit(DateOnly.FromDateTime(DateTime.UtcNow), warehouse, employee, tag + " receipt", "vi-VN", [line]);
        _scenario = "duplicate-product-before-dispatch";
        var duplicate = new ReceiptDraftWrite(scope, Key, input with { Lines = [line, line with { LineId = Guid.NewGuid() }] }, null);
        Require((await service.SubmitAsync(session, duplicate, ct)).Errors.Any(error => error.Code == "GoodsReceipt.DuplicateProduct") && wire.Writes == 0
            && await journal.ReadAsync(scope.Origin, ct) is null);
        Pass();

        _scenario = "trusted-https-create-and-exact-readback";
        var create = new ReceiptDraftWrite(scope, Key, input, null);
        Require((await service.SubmitAsync(session, create, ct)).Recovery.Status == RecoveryStatus.Committed
            && create.Saved is { ReceiptId: > 0, PendingIdentity: null } && wire.Writes == 1
            && wire.LastIdentity is { Kind: "Receipt.Create" } && await journal.ReadAsync(scope.Origin, ct) is null);
        var created = create.Saved;
        long id = created.ReceiptId.Value;
        var detail = await client.GetReceiptAsync(id, ct);
        Require(detail.Status == DocumentStatus.Draft && detail.Version == created.OriginalVersion
            && detail.Lines is [{ ProductId: var actual, Quantity: 1.0001m, UnitCost: 2.5000m }] && actual == product);
        Print("CREATE", wire.LastIdentity, id);
        Pass();

        _scenario = "trusted-https-update-keeps-four-place-wire-precision";
        var changedLine = created.Lines.Single() with { Quantity = "3,0001", UnitCost = "2,5000" };
        var update = new ReceiptDraftWrite(scope, Key, created with { Lines = [changedLine] }, created);
        Require((await service.SubmitAsync(session, update, ct)).Recovery.Status == RecoveryStatus.Committed
            && update.Saved is { PendingIdentity: null } updated && updated.OriginalVersion != created.OriginalVersion
            && wire.Writes == 2 && wire.LastIdentity is { Kind: "Receipt.Update" });
        var current = update.Saved!;
        detail = await client.GetReceiptAsync(id, ct);
        Require(detail.Status == DocumentStatus.Draft && detail.Version == current.OriginalVersion
            && detail.Lines is [{ Quantity: 3.0001m, UnitCost: 2.5000m }] && current.Lines.Single().LineId == line.LineId);
        Print("UPDATE", wire.LastIdentity, id);
        Pass();

        _scenario = "stale-original-rowversion-never-dispatches";
        var stale = new ReceiptDraftWrite(scope, "receipt:stale", created, null);
        var conflict = await service.SubmitAsync(session, stale, ct);
        Require(conflict.Recovery.Status == RecoveryStatus.AdmissionRejected && conflict.Errors.Any(error => error.Code == "GoodsReceipt.ConcurrencyConflict")
            && wire.Writes == 2 && await journal.ReadAsync(scope.Origin, ct) is null);
        Pass();

        _scenario = "receipt-offset-list-and-detail";
        var page = await client.ListReceiptsAsync(new ReceiptQuery(PageSize: 1, Search: detail.ReceiptNumber), ct);
        var nextPage = await client.ListReceiptsAsync(new ReceiptQuery(PageNumber: 2, PageSize: 1, Search: detail.ReceiptNumber), ct);
        Require(page is { PageNumber: 1, PageSize: 1, TotalCount: 1 } && page.Items.Single().ReceiptId == id
            && nextPage is { PageNumber: 2, PageSize: 1, TotalCount: 1 } && nextPage.Items.Count == 0);
        Pass();

        _scenario = "persist-exact-identity-before-post-and-drop-https-ack";
        wire.DropPostAck = true;
        var post = new ReceiptDraftWrite(scope, Key, current, current);
        var result = await service.PostAsync(session, post, ct);
        var pending = await journal.ReadAsync(scope.Origin, ct);
        Require(result.Recovery.Status == RecoveryStatus.PendingUnknown && wire.Writes == 3 && wire.DroppedAcks == 1
            && pending is { Kind: "Receipt.Post" } && pending.TargetId == id
            && (await drafts.ReadAsync(scope, Key, ct))?.PendingIdentity == pending);
        Print("POST", pending, id);
        Pass();

        _scenario = "same-origin-pending-fence-blocks-new-write";
        var second = new ReceiptDraftWrite(scope, "receipt:another", input, null);
        Require((await service.SubmitAsync(session, second, ct)).Recovery.Status == RecoveryStatus.PendingUnknown
            && wire.Writes == 3 && second.Saved is null && await journal.ReadAsync(scope.Origin, ct) == pending);
        Pass();
    }

    private async Task RecoverAsync(SessionClient client, SessionSnapshot session, ReceiptWriteService service,
        ReceiptDrafts drafts, SqlitePendingOperationStore journal, DraftScope scope, ReceiptWire wire, string tag, CancellationToken ct)
    {
        _scenario = "restart-recovers-exact-post-without-resend";
        var saved = await drafts.ReadAsync(scope, Key, ct);
        var pending = await journal.ReadAsync(scope.Origin, ct);
        Require(saved is { Note: not null } && saved.Note.StartsWith(tag + " ", StringComparison.Ordinal)
            && pending is { Kind: "Receipt.Post", TargetId: > 0 } && saved.PendingIdentity == pending);
        _scenario = "read-only-actor-cannot-dispatch-and-preserves-writer-intent";
        using (var readOnlyClient = new SessionClient(cookies => new FaultHandler(wire,
            new HttpClientHandler { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false })))
        {
            var reader = await readOnlyClient.LoginAsync(session.Profile, "vps106a_ci_read", Required("AD05A_LIVE_DENIED_PASSWORD"), ct);
            var readerScope = scope with { ActorUserId = reader.Identity.UserId };
            Require(readerScope != scope);
            var grants = await ((IReceiptWriteApi)readOnlyClient).ReadReceiptWriteContextAsync(reader, ct);
            Require(!grants.CanWrite && !grants.CanPost);
            var readerService = new ReceiptWriteService(readOnlyClient, new(readOnlyClient, journal, readOnlyClient, readOnlyClient, readOnlyClient),
                new SqliteReceiptDraftWriteStore(journal, new SqliteLocalDraftStore(Required("AD05A_LIVE_JOURNAL"))));
            var denied = new ReceiptDraftWrite(readerScope, "receipt:denied", saved with
            {
                PendingIdentity = null,
                PendingSubmission = null
            }, null);
            Require((await readerService.PostAsync(reader, denied, ct)).Recovery.Status == RecoveryStatus.AdmissionRejected
                && wire.Writes == 0 && await journal.ReadAsync(scope.Origin, ct) == pending
                && await drafts.ReadAsync(readerScope, "receipt:denied", ct) is null);
            await readOnlyClient.LogoutAsync(ct);
        }
        Pass();

        _scenario = "restart-recovers-exact-post-without-resend";
        var command = new ReceiptDraftWrite(scope, Key, saved, saved);
        var recovered = await service.CheckAsync(session, command, ct);
        Require(recovered.Status == RecoveryStatus.Committed && recovered.ResultId == pending.TargetId
            && wire.Writes == 0 && wire.Resolutions > 0 && command.Saved is { IsPosted: true, PendingIdentity: null }
            && await journal.ReadAsync(scope.Origin, ct) is null);
        Require(await drafts.ReadAsync(scope, Key, ct) is { IsPosted: true, PendingIdentity: null });
        Pass();

        _scenario = "authorized-readback-confirms-posted-receipt-and-ledger";
        var detail = await client.GetReceiptAsync(pending.TargetId.Value, ct);
        Require(detail.Status == DocumentStatus.Posted && detail.Version != saved.OriginalVersion && detail.PostedAtUtc is not null
            && detail.Lines is [{ Quantity: 3.0001m, UnitCost: 2.5000m }]);
        var stockCard = await client.ListStockCardAsync(new StockCardQuery(detail.Warehouse.Id, detail.Lines.Single().ProductId, PageSize: 100), ct);
        var movement = stockCard.Items.SingleOrDefault(item => item.DocumentId == detail.ReceiptId && item.DocumentType == "GoodsReceipt");
        Require(movement is { QuantityChange: 3.0001m, ValueChange: 7.5003m } && wire.Writes == 0);
        Console.WriteLine($"POSTED {detail.ReceiptId} {Convert.ToHexString(Convert.FromBase64String(detail.Version))} {detail.Lines.Single().ReceiptLineId} {movement.LedgerId}");
        Pass();
    }

    private void Pass() => Console.WriteLine($"PASS {_scenario}");

    private static void Print(string kind, PendingOperation pending, long id) =>
        Console.WriteLine($"{kind} {pending.OperationId:D} {pending.Fingerprint} {id}");

    private static int Id(string key) => int.Parse(Required(key), CultureInfo.InvariantCulture);

    private static string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
        ? value : throw new InvalidOperationException("Missing isolated fixture configuration.");

    internal static void Require([DoesNotReturnIf(false)] bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertion(line);
    }
}

file sealed class ProbeAssertion(int line) : Exception
{
    internal int Line { get; } = line;
}

file sealed class ReceiptWire
{
    internal int Writes { get; set; }
    internal int Resolutions { get; set; }
    internal int DroppedAcks { get; set; }
    internal bool DropPostAck { get; set; }
    internal PendingOperation? LastIdentity { get; set; }
    internal Func<Guid, CancellationToken, Task>? BeforeWrite { get; set; }
}

file sealed class FaultHandler(ReceiptWire wire, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get && path.EndsWith("/resolution", StringComparison.Ordinal))
            wire.Resolutions++;

        bool isMutation = path.StartsWith("/api/v1/goods-receipts", StringComparison.Ordinal)
            && (request.Method == HttpMethod.Post || request.Method == HttpMethod.Put);
        if (!isMutation)
            return await base.SendAsync(request, cancellationToken);

        wire.Writes++;
        if (wire.BeforeWrite is { } before)
            await before(Guid.Parse(request.Headers.GetValues("Idempotency-Key").Single()), cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        if (!wire.DropPostAck || !path.EndsWith("/post", StringComparison.Ordinal) || !response.IsSuccessStatusCode)
            return response;
        wire.DropPostAck = false;
        wire.DroppedAcks++;
        response.Dispose();
        throw new HttpRequestException("Injected lost ACK after a trusted HTTPS response.");
    }
}
