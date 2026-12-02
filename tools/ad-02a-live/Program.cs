using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

var exerciseRefresh = args is ["--exercise-refresh"];
if (args.Length != 0 && !exerciseRefresh)
{
    Console.Error.WriteLine("Usage: Probe [--exercise-refresh]");
    return 2;
}

const string Origin = "AD02A_LIVE_ORIGIN";
const string AdminUsername = "AD02A_LIVE_ADMIN_USERNAME";
const string AdminPassword = "AD02A_LIVE_ADMIN_PASSWORD";
const string CatalogUsername = "AD02A_LIVE_CATALOG_USERNAME";
const string CatalogPassword = "AD02A_LIVE_CATALOG_PASSWORD";
const string ProductCode = "AD02A_LIVE_PRODUCT_CODE";

var completed = 0;
var scenario = "client fixture setup";
try
{
    var profile = ConnectionProfile.Create("AD-02A synthetic", Required(Origin));
    if (!profile.Origin.IsLoopback)
        throw new ArgumentException("A loopback HTTPS origin is required.");
    var writerName = Required(AdminUsername);
    var catalogName = Required(CatalogUsername);
    if (writerName.Equals(catalogName, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("Use two separate synthetic actors.");
    var code = Required(ProductCode);

    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    var token = deadline.Token;
    using var session = new SessionClient();
    IReadApi reads = session;

    scenario = "HTTPS login and /me admit the seeded actor";
    var writer = await session.LoginAsync(profile, writerName, Required(AdminPassword), token);
    Check(writer.Identity.UserId > 0 && writer.Identity.Username == writerName);

    scenario = "four per-feature capabilities via HTTPS";
    Check(writer.Capabilities.Count == 4 && writer.Capabilities.TryGetValue("sales", out var sales) &&
        sales == new SessionCapabilities(true, true, true));

    scenario = "typed SQL-backed product search and page";
    var page = await reads.ListProductsAsync(new CatalogQuery(code, PageSize: 1), token);
    Check(page is { PageNumber: 1, PageSize: 1, TotalCount: 1 } && page.Items is [{ Id: > 0 }] &&
        page.Items[0].Code == code);

    scenario = "typed SQL-backed product detail";
    var product = await reads.GetProductAsync(page.Items[0].Id, token);
    Check(product == page.Items[0]);

    scenario = "WEB5 context matches actor and grants document capability";
    Check(await session.AssessAsync(WriteCapabilityProfile.DocumentWeb5, "Sales.Create", token) ==
        WriteCapabilityAssessment.Supported);

    scenario = "schema13 Master capability absent";
    Check(await session.AssessAsync(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Update", token) ==
        WriteCapabilityAssessment.UnverifiedContext);

    if (exerciseRefresh)
    {
        scenario = "concurrent typed reads renew expired bearer through refresh cookie";
        // A one-minute Host bearer plus the configured 30-second validation skew.
        await Task.Delay(TimeSpan.FromSeconds(95), token);
        var results = await Task.WhenAll(reads.GetProductAsync(product.Id, token), reads.GetProductAsync(product.Id, token));
        Check(results.All(item => item == product) && session.Current is { } refreshed &&
            !ReferenceEquals(writer, refreshed) && writer.Generation == refreshed.Generation);
    }

    scenario = "account switch reloads identity and permissions";
    var reader = await session.LoginAsync(profile, catalogName, Required(CatalogPassword), token);
    Check(reader.Identity.Username == catalogName && reader.Identity.UserId != writer.Identity.UserId &&
        reader.Generation != writer.Generation && reader.Capabilities.TryGetValue("sales", out sales) &&
        sales == new SessionCapabilities(false, false, false));

    scenario = "second actor can read product detail";
    Check(await reads.GetProductAsync(product.Id, token) == product);

    scenario = "forbidden read is classified";
    try
    {
        await reads.ListSalesAsync(new SalesQuery(), token);
        Check(false);
    }
    catch (ClientApiException error) when (error.Failure == ApiFailure.Forbidden && error.HttpStatus == 403)
    {
        Check(true);
    }

    scenario = "HTTPS logout and local invalidation";
    await session.LogoutAsync(token);
    Check(session.Current is null);
    Console.WriteLine($"PASS {completed} scenarios");
    return 0;
}
catch (ClientApiException error)
{
    Console.Error.WriteLine($"FAIL {scenario} (failure={error.Failure}, status={error.HttpStatus})");
    return 1;
}
catch (Exception error)
{
    Console.Error.WriteLine($"FAIL {scenario} ({error.GetType().Name})");
    return 1;
}

void Check(bool condition)
{
    if (!condition)
        throw new InvalidOperationException();
    completed++;
    Console.WriteLine($"PASS {scenario}");
}

static string Required(string variable) =>
    Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
        ? value : throw new InvalidOperationException();
