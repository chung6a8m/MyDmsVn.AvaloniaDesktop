using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Contracts.Tests.Harness;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.PendingOperations;

internal static class LegacyWeb4Probe
{
    private const string SalesPath = "/api/v1/sales-receipts";
    private const string ContextPath = "/api/v1/operations/context";
    private const string EpochHeader = "X-MyDmsVn-Deployment-Epoch";
    private const string FingerprintHeader = "X-MyDmsVn-Operation-Fingerprint";
    private const string Writer = "vps04a_ci_writer";
    private const string Denied = "vps04a_ci_denied";

    // No AvaloniaDesktop revision emits new WEB4 writes. This fixture-only writer replays the
    // historical wire shape, retaining its exact identity in a version-one journal before dispatch.
    public static async Task DispatchAsync(ConnectionProfile profile, string directory, SalesDocumentWire draft, string password)
    {
        Require(Path.IsPathFullyQualified(directory) && !Directory.Exists(directory));
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = profile.Origin,
            Timeout = TimeSpan.FromSeconds(15)
        };
        var origin = PendingOperation.CanonicalOrigin(profile.Origin);
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { username = Writer, password })
        };
        login.Headers.Add("Origin", origin);
        login.Headers.Add("X-Requested-With", "XMLHttpRequest");
        using var loggedIn = await http.SendAsync(login);
        using var auth = await ReadOkAsync(loggedIn);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            auth.RootElement.GetProperty("data").GetProperty("accessToken").GetString());

        using var contextResponse = await http.GetAsync(ContextPath);
        using var context = await ReadOkAsync(contextResponse);
        var admitted = context.RootElement.GetProperty("data");
        Require(admitted.GetProperty("contractVersion").GetString() == "web4-v1");
        var identity = new PendingOperation(origin, "web4-v1",
            admitted.GetProperty("deploymentEpoch").GetGuid(), admitted.GetProperty("actorUserId").GetInt32(),
            Guid.NewGuid(), CanonicalIntent.Hash(new("Sales.Create", "POST", SalesPath, null, new SalesPayload(draft))),
            "Sales.Create", "POST", SalesPath, null);
        identity.ValidateForRecovery();

        SeedV1(directory, identity);
        var differentFingerprint = (identity.Fingerprint[0] == 'a' ? 'b' : 'a') + identity.Fingerprint[1..];
        SeedV1(Path.Combine(directory, "wrong-fingerprint"), identity with { Fingerprint = differentFingerprint });

        using var request = new HttpRequestMessage(HttpMethod.Post, SalesPath)
        {
            Content = new ByteArrayContent(WireCodec.EncodeSales(draft)),
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Idempotency-Key", identity.OperationId.ToString("D"));
        request.Headers.Add(EpochHeader, identity.DeploymentEpoch.ToString("D"));
        request.Headers.ConnectionClose = true;
        request.Headers.ExpectContinue = false;
        using var committed = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Require(committed.StatusCode == HttpStatusCode.OK);
        // Drop the body before any result parser or settlement can observe it.
    }

    public static async Task RecoverAsync(ConnectionProfile profile, string directory, string password, string deniedPassword)
    {
        var token = CancellationToken.None;
        var origin = PendingOperation.CanonicalOrigin(profile.Origin);
        var journal = new SqlitePendingOperationStore(directory);
        var wrongJournal = new SqlitePendingOperationStore(Path.Combine(directory, "wrong-fingerprint"));
        LegacyReads? wire = null;
        using var client = new SessionClient(cookies => wire = new LegacyReads(
            new HttpClientHandler { CookieContainer = cookies, UseCookies = true, AllowAutoRedirect = false }));
        var coordinator = new WriteRecoveryCoordinator(client, journal, client, client, client);
        var wrongCoordinator = new WriteRecoveryCoordinator(client, wrongJournal, client, client, client);

        Require(JournalVersion(directory) == 1);
        var identity = await journal.ReadAsync(origin, token) ?? throw new InvalidOperationException();
        Require(identity.Protocol == "web4-v1" && JournalVersion(directory) == 2);
        var other = await client.LoginAsync(profile, Denied, deniedPassword, token);
        Require((await coordinator.CheckAsync(other, token)).Status == RecoveryStatus.DifferentActor);
        Require(wire is { Contexts: 0, Statuses: 0 } && await journal.ReadAsync(origin, token) == identity);
        Console.WriteLine("PASS web4-wrong-actor-keeps-migrated-fence-without-read");
        await client.LogoutAsync(token);

        var writer = await client.LoginAsync(profile, Writer, password, token);
        var master = new PendingOperation(origin, "master-write-v1", identity.DeploymentEpoch, writer.Identity.UserId,
            Guid.NewGuid(), new string('c', 64), "Catalog.products.Create", "POST", "/api/v1/catalog/products", null);
        Require(!await journal.TryReserveAsync(master, token) && await journal.ReadAsync(origin, token) == identity);
        Console.WriteLine("PASS web4-fence-blocks-master-write-same-origin");

        var wrong = await wrongJournal.ReadAsync(origin, token) ?? throw new InvalidOperationException();
        Require(wrong != identity && (wrong with { Fingerprint = identity.Fingerprint }) == identity);
        Require((await wrongCoordinator.CheckAsync(writer, token)).Status == RecoveryStatus.PendingUnknown);
        Require(wire is { Contexts: 1, Statuses: 1, LastStatus: HttpStatusCode.NotFound or HttpStatusCode.Conflict }
            && wire.Fingerprint == wrong.Fingerprint && await wrongJournal.ReadAsync(origin, token) == wrong);
        Require(!await wrongJournal.TryReserveAsync(master, token));
        Console.WriteLine("PASS web4-wrong-fingerprint-keeps-fence-after-real-status");

        var recovered = await coordinator.CheckAsync(writer, token);
        Require(recovered.Status == RecoveryStatus.Committed && recovered.ResultId > 0);
        Require(wire is { Contexts: 2, Statuses: 2, LastStatus: HttpStatusCode.OK } &&
            wire.Path == $"/api/v1/operations/{identity.OperationId:D}" && wire.Fingerprint == identity.Fingerprint
            && wire.Epoch == identity.DeploymentEpoch.ToString("D") && await journal.ReadAsync(origin, token) is null);
        Console.WriteLine("PASS web4-exact-v1-context-and-status-settle-without-business-post");

        Require(await journal.TryReserveAsync(master, token) && await journal.ReadAsync(origin, token) == master);
        Console.WriteLine("PASS master-write-reserves-fence-only-after-exact-settlement");
        await client.LogoutAsync(token);
    }

    private static async Task<JsonDocument> ReadOkAsync(HttpResponseMessage response)
    {
        Require(response.StatusCode == HttpStatusCode.OK);
        using var content = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(content);
    }

    private static void SeedV1(string directory, PendingOperation identity)
    {
        Directory.CreateDirectory(directory);
        using (File.Open(Path.Combine(directory, "pending-operations.sqlite3"), FileMode.CreateNew)) { }
        using var db = OpenJournal(directory);
        using var transaction = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            PRAGMA application_id = 1297698894;
            PRAGMA user_version = 1;
            CREATE TABLE pending_operations (
                origin TEXT PRIMARY KEY, protocol TEXT NOT NULL, deployment_epoch TEXT NOT NULL,
                actor_user_id INTEGER NOT NULL, operation_id TEXT NOT NULL, fingerprint TEXT NOT NULL,
                kind TEXT NOT NULL, method TEXT NOT NULL, route_scope TEXT NOT NULL, target_id INTEGER
            );
            INSERT INTO pending_operations VALUES
                ($origin, $protocol, $epoch, $actor, $operation, $fingerprint, $kind, 'POST', $path, NULL);
            """;
        command.Parameters.AddWithValue("$origin", identity.Origin);
        command.Parameters.AddWithValue("$protocol", identity.Protocol);
        command.Parameters.AddWithValue("$epoch", identity.DeploymentEpoch.ToString("D"));
        command.Parameters.AddWithValue("$actor", identity.ActorUserId);
        command.Parameters.AddWithValue("$operation", identity.OperationId.ToString("D"));
        command.Parameters.AddWithValue("$fingerprint", identity.Fingerprint);
        command.Parameters.AddWithValue("$kind", identity.Kind);
        command.Parameters.AddWithValue("$path", identity.RouteScope);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static long JournalVersion(string directory)
    {
        using var db = OpenJournal(directory);
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    private static SqliteConnection OpenJournal(string directory)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "pending-operations.sqlite3"),
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        try
        {
            db.Open();
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Unexpected legacy fixture result.");
    }

    private sealed class LegacyReads(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        public int Contexts { get; private set; }
        public int Statuses { get; private set; }
        public string? Path { get; private set; }
        public string? Fingerprint { get; private set; }
        public string? Epoch { get; private set; }
        public HttpStatusCode LastStatus { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string path = request.RequestUri!.AbsolutePath;
            Require(request.Method == HttpMethod.Get || path.StartsWith("/api/v1/auth/", StringComparison.Ordinal));
            Require(!path.StartsWith("/api/v2/operations/", StringComparison.Ordinal));
            if (path == ContextPath)
                Contexts++;
            if (path == ContextPath || !path.StartsWith("/api/v1/operations/", StringComparison.Ordinal))
                return await base.SendAsync(request, token);

            Statuses++;
            Path = path;
            Fingerprint = request.Headers.GetValues(FingerprintHeader).Single();
            Epoch = request.Headers.GetValues(EpochHeader).Single();
            var response = await base.SendAsync(request, token);
            LastStatus = response.StatusCode;
            return response;
        }
    }
}
