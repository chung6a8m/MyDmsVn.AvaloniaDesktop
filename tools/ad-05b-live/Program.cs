using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

return await new Probe().RunAsync(args);

file sealed class Probe
{
    private const string Balances = "inventory-balances";
    private const string Card = "inventory-stock-card";
    private const string Writer = "vps04a_ci_writer";
    private const string Reader = "vps04a_ci_denied";
    private static readonly CultureInfo Wire = CultureInfo.InvariantCulture;
    private string _scenario = "fixture admission";

    public async Task<int> RunAsync(string[] args)
    {
        try
        {
            Require(args is ["baseline"] or ["after-post"] or ["card-only"] or ["revoked"]);
            Require(Required("AD05B_LIVE_FIXTURE") == "isolated-development-sql");
            var profile = ConnectionProfile.Create("AD05B fixture", Required("AD05B_LIVE_ORIGIN"));
            Require(profile.Origin.Host == "localhost" && !profile.Origin.IsDefaultPort);
            int warehouseId = Int(Required("VPS04A_LIVE_WAREHOUSE_ID"));
            int productId = Int(Required("VPS04A_LIVE_PRODUCT_ID"));
            Require(warehouseId > 0 && productId > 0);
            var oracle = ReadOracle("AD05B_LIVE_ORACLE");
            var balanceQuery = new BalanceQuery(PageSize: 200, ProductId: productId);
            var cardQuery = new StockCardQuery(warehouseId, productId, PageSize: 200);
            var selectedBalance = oracle.Balances.Single(row => row.Warehouse.Id == warehouseId);
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var ct = deadline.Token;
            using var client = new SessionClient();
            if (args[0] == "card-only")
            {
                Start("stock-card grant is independent of balance, receipt and product access");
                var reader = await client.LoginAsync(profile, Reader, Required("AD05B_LIVE_READER_PASSWORD"), ct);
                Require(CanRead(reader, Card) && !CanRead(reader, Balances) && !CanRead(reader, "goods-receipts"));
                await RequireForbidden(() => client.ListBalancesAsync(balanceQuery, ct));
                await RequireForbidden(() => client.ListReceiptsAsync(new(), ct));
                await RequireForbidden(() => client.ListProductsAsync(new(), ct));
                var card = await client.ListStockCardAsync(cardQuery, ct);
                RequireCards(card, oracle.Card);
                Pass();
            }
            else if (args[0] == "revoked")
            {
                Start("after revocation the same fixture actor again receives HTTP 403 on both reads");
                var reader = await client.LoginAsync(profile, Reader, Required("AD05B_LIVE_READER_PASSWORD"), ct);
                Require(!CanRead(reader, Card) && !CanRead(reader, Balances));
                await RequireForbidden(() => client.ListStockCardAsync(cardQuery, ct));
                await RequireForbidden(() => client.ListBalancesAsync(balanceQuery, ct));
                Pass();
            }
            else
            {
                Start(args[0] == "baseline" ? "writer receives independent inventory read capabilities"
                    : "writer retains both inventory read capabilities after the synthetic receipt post");
                var writer = await client.LoginAsync(profile, Writer, Required("AD05B_LIVE_WRITER_PASSWORD"), ct);
                Require(CanRead(writer, Balances) && CanRead(writer, Card));
                Pass();
                if (args[0] == "baseline")
                    await CheckBaseline(client, profile, writer, oracle, selectedBalance, balanceQuery, cardQuery, ct);
                else
                    await CheckPosted(client, oracle, selectedBalance, balanceQuery, cardQuery, ct);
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

    private async Task CheckBaseline(SessionClient client, ConnectionProfile profile, SessionSnapshot writer,
        Oracle oracle, StockBalance selectedBalance, BalanceQuery balances, StockCardQuery card,
        CancellationToken ct)
    {
        Start("balance warehouse, product and search filters preserve SQL quantity, value and average");
        var found = await client.ListBalancesAsync(balances with
        {
            WarehouseId = card.WarehouseId,
            Search = " " + selectedBalance.Product.Code + " ",
        }, ct);
        Require(found.TotalCount == 1 && found.Items is [var row] && row == selectedBalance);
        var excluded = await client.ListBalancesAsync(balances with { Search = "no-such-inventory-product-733018" }, ct);
        Require(excluded.TotalCount == 0 && excluded.Items.Count == 0);
        Pass();

        Start("balance maximum-size and offset pages match SQL order and count");
        var allBalances = await client.ListBalancesAsync(balances, ct);
        Require(allBalances.PageSize == 200 && allBalances.TotalCount == oracle.Balances.Count
            && allBalances.Items.SequenceEqual(oracle.Balances) && oracle.Balances.Count >= 2);
        var first = await client.ListBalancesAsync(balances with { PageSize = 1 }, ct);
        var second = await client.ListBalancesAsync(balances with { PageSize = 1, PageNumber = 2 }, ct);
        var beyond = await client.ListBalancesAsync(balances with { PageSize = 1, PageNumber = int.MaxValue }, ct);
        Require(first.TotalCount == allBalances.TotalCount && second.TotalCount == allBalances.TotalCount
            && first.Items is [var firstRow] && firstRow == oracle.Balances[0]
            && second.Items is [var secondRow] && secondRow == oracle.Balances[1]
            && beyond.TotalCount == allBalances.TotalCount && beyond.Items.Count == 0);
        Pass();

        Start("stock card maximum-size and offset pages match ledger and valuation SQL");
        var allCard = await client.ListStockCardAsync(card, ct);
        Require(allCard.PageSize == 200 && oracle.Card.Count >= 2);
        RequireCards(allCard, oracle.Card);
        var firstCard = await client.ListStockCardAsync(card with { PageSize = 1 }, ct);
        var secondCard = await client.ListStockCardAsync(card with { PageSize = 1, PageNumber = 2 }, ct);
        var beyondCard = await client.ListStockCardAsync(card with { PageSize = 1, PageNumber = int.MaxValue }, ct);
        Require(firstCard.TotalCount == allCard.TotalCount && secondCard.TotalCount == allCard.TotalCount
            && firstCard.Items.Count == 1 && Matches(firstCard.Items[0], oracle.Card[0])
            && secondCard.Items.Count == 1 && Matches(secondCard.Items[0], oracle.Card[1])
            && beyondCard.TotalCount == allCard.TotalCount && beyondCard.Items.Count == 0);
        Pass();

        Start("stock card date bounds are inclusive to seven digits and accept equivalent local instants");
        var earliest = oracle.Card[0].PostedAt;
        var identical = earliest.ToOffset(TimeSpan.FromHours(7)).ToUniversalTime();
        var bounded = await client.ListStockCardAsync(card with { FromUtc = identical, ToUtc = identical }, ct);
        RequireCards(bounded, oracle.Card.Where(item => item.PostedAt == earliest).ToArray());
        var empty = await client.ListStockCardAsync(card with { ToUtc = earliest.AddTicks(-1) }, ct);
        RequireCards(empty, []);
        var later = await client.ListStockCardAsync(card with { FromUtc = earliest.AddTicks(1) }, ct);
        RequireCards(later, oracle.Card.Where(item => item.PostedAt > earliest).ToArray());
        Pass();

        Start("switching to an unprivileged actor rejects both inventory reads");
        var denied = await client.LoginAsync(profile, Reader, Required("AD05B_LIVE_READER_PASSWORD"), ct);
        Require(denied.Generation != writer.Generation && denied.Identity.UserId != writer.Identity.UserId
            && !CanRead(denied, Balances) && !CanRead(denied, Card));
        await RequireForbidden(() => client.ListBalancesAsync(balances, ct));
        await RequireForbidden(() => client.ListStockCardAsync(card, ct));
        Pass();
    }

    private async Task CheckPosted(SessionClient client, Oracle oracle, StockBalance selectedBalance,
        BalanceQuery balances, StockCardQuery card, CancellationToken ct)
    {
        var baseline = ReadOracle("AD05B_LIVE_BASELINE_ORACLE");
        var previousBalance = baseline.Balances.Single(row => row.Warehouse.Id == card.WarehouseId);
        Start("fresh balance after synthetic receipt post matches SQL deltas and server average");
        Require(selectedBalance.Quantity - previousBalance.Quantity == 3.0001m
            && selectedBalance.InventoryValue - previousBalance.InventoryValue == 7.5003m);
        var result = await client.ListBalancesAsync(balances with { WarehouseId = card.WarehouseId }, ct);
        Require(result.TotalCount == 1 && result.Items is [var row] && row == selectedBalance);
        Pass();

        Start("fresh stock card adds exactly one receipt movement at the SQL posting instant");
        Require(oracle.Card.Count == baseline.Card.Count + 1 && oracle.Card.Take(baseline.Card.Count).SequenceEqual(baseline.Card));
        var latest = oracle.Card[^1];
        Require(latest is { DocumentType: "GoodsReceipt", Quantity: 3.0001m, Value: 7.5003m });
        var movement = await client.ListStockCardAsync(card with { FromUtc = latest.PostedAt, ToUtc = latest.PostedAt }, ct);
        RequireCards(movement, [latest]);
        Pass();
    }

    private static Oracle ReadOracle(string variable)
    {
        string path = Required(variable);
        Require(Path.IsPathFullyQualified(path));
        var balances = new List<StockBalance>();
        var card = new List<OracleMovement>();
        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split('|');
            switch (parts)
            {
                case ["ENV", _, _]:
                    break;
                case ["B", _, _, _, _, _, _, _, _, var quantity, var value, var average]:
                    balances.Add(new StockBalance(Reference(parts, 1), Reference(parts, 5), Decimal(quantity),
                        Decimal(value), average.Length == 0 ? null : Decimal(average)));
                    break;
                case ["C", var id, var utc, var type, var documentId, var number, var change, var value,
                    _, _, _, _, _, _, _, _]:
                    card.Add(new OracleMovement(Long(id), Instant(utc), type, Long(documentId), number,
                        Decimal(change), Decimal(value), Reference(parts, 8), Reference(parts, 12)));
                    break;
                default:
                    throw new FormatException("Unexpected fixture oracle row.");
            }
        }
        return new Oracle(balances, card);
    }

    private static void RequireCards(ReadPage<StockMovement> page, IReadOnlyList<OracleMovement> oracle)
    {
        Require(page.TotalCount == oracle.Count && page.Items.Count == oracle.Count);
        Require(page.Items.Zip(oracle, Matches).All(match => match));
    }

    private static bool Matches(StockMovement actual, OracleMovement expected) =>
        actual.LedgerId == expected.LedgerId && Instant(actual.PostedAtUtc) == expected.PostedAt
        && actual.DocumentType == expected.DocumentType && actual.DocumentId == expected.DocumentId
        && actual.DocumentNumber == expected.DocumentNumber && actual.QuantityChange == expected.Quantity
        && actual.ValueChange == expected.Value && actual.Warehouse == expected.Warehouse && actual.Product == expected.Product;

    private static async Task RequireForbidden(Func<Task> request)
    {
        try
        {
            await request();
        }
        catch (ClientApiException error) when (error is { Failure: ApiFailure.Forbidden, HttpStatus: 403, Code: "Auth.Forbidden" })
        {
            return;
        }
        throw new InvalidOperationException("Expected the HTTP 403 Auth.Forbidden error envelope.");
    }

    private static bool CanRead(SessionSnapshot session, string feature) =>
        session.Capabilities.TryGetValue(feature, out var access) && access.CanRead && !access.CanWrite && !access.CanPost;

    private static CatalogReference Reference(string[] parts, int start) =>
        new(Int(parts[start]), parts[start + 1], parts[start + 2], parts[start + 3] == "1");
    private static int Int(string value) => int.Parse(value, NumberStyles.None, Wire);
    private static long Long(string value) => long.Parse(value, NumberStyles.None, Wire);
    private static decimal Decimal(string value) => decimal.Parse(value, NumberStyles.Number, Wire);
    private static DateTimeOffset Instant(string value) =>
        DateTimeOffset.ParseExact(value, ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            Wire, DateTimeStyles.AssumeUniversal);

    private static string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
        ? value : throw new InvalidOperationException("Missing fixture setting.");

    private static void Require([DoesNotReturnIf(false)] bool condition, [CallerLineNumber] int line = 0)
    {
        if (!condition)
            throw new ProbeAssertion(line);
    }

    private void Start(string scenario) => _scenario = scenario;
    private void Pass() => Console.WriteLine($"PASS {_scenario}");

    private sealed record Oracle(IReadOnlyList<StockBalance> Balances, IReadOnlyList<OracleMovement> Card);
    private sealed record OracleMovement(long LedgerId, DateTimeOffset PostedAt, string DocumentType,
        long DocumentId, string DocumentNumber, decimal Quantity, decimal Value, CatalogReference Warehouse,
        CatalogReference Product);
    private sealed class ProbeAssertion(int line) : Exception
    {
        public int Line { get; } = line;
    }
}
