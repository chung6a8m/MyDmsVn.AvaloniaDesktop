using System.Diagnostics.Tracing;
using System.Reflection;
using System.Text.Json;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

// The apphost loads this test-only hook before Main. Both archives retain their original
// assemblies and native libraries, including the baseline's production composition.
internal static class StartupHook
{
    private const string Origin = "https://package-fixture.example.test";
    private static readonly LocalDraft ExpectedDraft = new(new(Origin, "AD-07A fixture", 11),
        "sample-sales", "  Phiếu bán chưa xong…\r\nSố lượng: -1,\t", "42", "AQAAAAAAAAA=");
    private static readonly PendingOperation ExpectedPending = new(Origin, "web5-resolution-v1",
        Guid.Parse("804fd101-8a2c-4c71-b676-550f4afdd970"), 11,
        Guid.Parse("59e7b7e0-e0ee-443c-8b28-24370201f408"), new string('a', 64),
        "Sales.Create", "POST", "/api/v1/sales-receipts", null);

    private const int RelatedRoleId = 37;
    private static readonly PendingOperation Membership = ExpectedPending with
    {
        Protocol = "master-write-v1", Kind = "Security.User.SetMembership",
        RouteScope = "/api/v1/security/mutations", TargetId = 42
    };

    public static void Initialize()
    {
        if (Environment.GetCommandLineArgs() is not [_, "--smoke", var receipt] ||
            !Path.IsPathFullyQualified(receipt) || File.Exists(receipt))
            throw new InvalidOperationException("The package probe requires a fresh smoke receipt.");
        var mode = Environment.GetEnvironmentVariable("MYDMSVN_PACKAGE_STATE_PROBE");
        (PendingOperation Pending, bool Seed, bool Membership, bool HasRoleProperty, int? RoleId) fixture = mode switch
        {
            "seed" => (ExpectedPending, true, false, false, null),
            "read" => (ExpectedPending, false, false, false, null),
            "membership-seed" => (Membership, true, true, true, RelatedRoleId),
            "membership-prior-read" => (Membership, false, true, false, null),
            "membership-read" => (Membership, false, true, true, RelatedRoleId),
            "membership-legacy-seed" => (Membership, true, true, false, null),
            "membership-legacy-read" => (Membership, false, true, true, null),
            _ => throw new InvalidOperationException("Invalid package state probe mode.")
        };

        // The same hook runs against the candidate and the pre-AD-11 assembly.
        var roleProperty = fixture.Membership ? typeof(PendingOperation).GetProperty("RelatedSecurityRoleId") : null;
        Require(!fixture.Membership || (roleProperty is not null) == fixture.HasRoleProperty,
            "The package exposed an unexpected membership metadata field.");
        var expected = fixture.Pending with { };
        if (roleProperty is not null)
            roleProperty.SetValue(expected, fixture.RoleId);

        var requests = new HttpRequestCounter();
        var state = CheckStateAsync(receipt, fixture.Seed, expected).GetAwaiter().GetResult();
        // Keep the observer alive during the subsequent UI smoke and session shutdown.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            using (requests)
            using (var stream = new FileStream(receipt + ".state.json", FileMode.CreateNew, FileAccess.Write))
            {
                var report = new Dictionary<string, object?>
                {
                    ["schemaVersion"] = 1,
                    ["mode"] = mode,
                    ["draft"] = new
                    {
                        scope = new { state.Draft.Scope.Origin, state.Draft.Scope.Profile, state.Draft.Scope.ActorUserId },
                        state.Draft.DocumentKey, state.Draft.RawContent, state.Draft.ServerId, state.Draft.ServerVersion,
                    },
                    ["pending"] = new
                    {
                        state.Pending.Origin, state.Pending.Protocol, state.Pending.DeploymentEpoch, state.Pending.ActorUserId,
                        state.Pending.OperationId, state.Pending.Fingerprint, state.Pending.Kind, state.Pending.Method,
                        state.Pending.RouteScope, state.Pending.TargetId,
                    },
                    ["wrongActorDraftAbsent"] = true,
                    ["wrongProfileDraftAbsent"] = true,
                    ["sameOriginMasterWriteBlocked"] = true,
                    ["httpRequests"] = requests.Count,
                };
                if (fixture.Membership)
                {
                    report["membershipRoleFieldAvailable"] = roleProperty is not null;
                    report["relatedSecurityRoleId"] = roleProperty?.GetValue(state.Pending);
                }
                JsonSerializer.Serialize(stream, report, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            }
        };
    }

    private static async Task<(LocalDraft Draft, PendingOperation Pending)> CheckStateAsync(
        string receipt, bool seed, PendingOperation expected)
    {
        var entry = Assembly.GetEntryAssembly()!;
        var smokeType = entry.GetType("MyDmsVn.AvaloniaDesktop.Runtime.SmokeRun", throwOnError: true)!;
        var smoke = Activator.CreateInstance(smokeType, receipt);
        var paths = smokeType.GetProperty("Paths")!.GetValue(smoke);
        var compositionType = entry.GetType("MyDmsVn.AvaloniaDesktop.Runtime.RuntimeComposition", throwOnError: true)!;
        using var composition = (IDisposable)Activator.CreateInstance(compositionType, paths)!;
        var services = (IServiceProvider)compositionType.GetField("_provider", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(composition)!;
        var drafts = (ILocalDraftStore)services.GetService(typeof(ILocalDraftStore))!;
        var journal = (IPendingOperationStore)services.GetService(typeof(IPendingOperationStore))!;
        var scope = ExpectedDraft.Scope;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;

        if (seed)
        {
            Require(await drafts.ReadAsync(scope, ExpectedDraft.DocumentKey, token) is null &&
                await journal.ReadAsync(Origin, token) is null, "The baseline fixture already exists.");
            await drafts.SaveAsync(ExpectedDraft, token);
            Require(await journal.TryReserveAsync(expected, token), "Could not seed the baseline pending identity.");
        }

        var draft = await drafts.ReadAsync(scope, ExpectedDraft.DocumentKey, token);
        Require(draft == ExpectedDraft, "The scoped draft or its raw content changed.");
        Require(await drafts.ReadAsync(scope with { ActorUserId = 12 }, ExpectedDraft.DocumentKey, token) is null,
            "The draft crossed actor scope.");
        Require(await drafts.ReadAsync(scope with { Profile = "other-profile" }, ExpectedDraft.DocumentKey, token) is null,
            "The draft crossed profile scope.");
        Require(await journal.ReadAsync(Origin, token) == expected, "The pending identity changed.");
        var masterWrite = ExpectedPending with
        {
            Protocol = "master-write-v1",
            ActorUserId = 12,
            OperationId = Guid.Parse("de407ae8-feee-4889-8a82-4dbef79f4790"),
            Kind = "Catalog.products.Create",
            RouteScope = "/api/v1/catalog/products",
        };
        Require(!await journal.TryReserveAsync(masterWrite, token), "The existing pending intent lost its origin fence.");
        var pending = await journal.ReadAsync(Origin, token);
        Require(pending == expected, "The blocked reservation changed the pending identity.");
        return (draft!, pending!);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class HttpRequestCounter : EventListener
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.Http")
                EnableEvents(source, EventLevel.Informational);
        }

        protected override void OnEventWritten(EventWrittenEventArgs args)
        {
            if (args.EventName == "RequestStart")
                Interlocked.Increment(ref _count);
        }
    }
}
