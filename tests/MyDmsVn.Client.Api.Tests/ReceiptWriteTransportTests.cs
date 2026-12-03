using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.GoodsReceipts;
using MyDmsVn.Client.Api.Operations;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Tests;

public sealed class ReceiptWriteTransportTests
{
    private const string CapabilityRoute = "/api/v1/auth/capabilities?feature=goods-receipts";
    private const string ContextRoute = "/api/v2/operations/context";
    private const long ReceiptId = 9007199254740993;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("receipt-create")]
    [InlineData("receipt-update")]
    [InlineData("receipt-post")]
    [InlineData("200-ordered-receipt-lines")]
    public void Request_uses_the_pinned_receipt_fields_order_and_fingerprint(string name)
    {
        using var fixture = Open("web4-v1", "fingerprint-vectors");
        var vector = fixture.RootElement.GetProperty("vectors").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name);
        var intent = vector.GetProperty("intent");
        var body = intent.GetProperty("body");
        using var canonical = JsonDocument.Parse(vector.GetProperty("canonical").GetString()!);

        var (request, fingerprint) = name == "receipt-post"
            ? ReceiptWriteCodec.EncodePost(ReceiptId, body.GetProperty("expectedVersion").GetString()!)
            : ReceiptWriteCodec.Encode(Submission(intent, body));
        using var wire = JsonDocument.Parse(request);

        Assert.True(JsonElement.DeepEquals(canonical.RootElement.GetProperty("body"), wire.RootElement));
        Assert.Equal(vector.GetProperty("sha256").GetString(), fingerprint);
    }

    [Fact]
    public void Duplicate_products_invalid_precision_and_missing_original_version_are_rejected()
    {
        var first = new ReceiptSubmittedLine(Guid.NewGuid(), 7, 1, 0);
        var second = new ReceiptSubmittedLine(Guid.NewGuid(), 8, 2, 3);

        Assert.Throws<ArgumentException>(() => ReceiptWriteCodec.Encode(Submission([first, second with { ProductId = 7 }])));
        Assert.Throws<ArgumentException>(() => ReceiptWriteCodec.Encode(Submission([first, second with { Quantity = 0.00001m }])));
        Assert.Throws<ArgumentException>(() => ReceiptWriteCodec.Encode(Submission([first, second with { UnitCost = 1.00001m }])));
        Assert.Throws<ArgumentException>(() => ReceiptWriteCodec.Encode(Submission([first], ReceiptId)));
        Assert.Throws<ArgumentException>(() => ReceiptWriteCodec.EncodePost(ReceiptId, "AA=="));

        static ReceiptSubmission Submission(IReadOnlyList<ReceiptSubmittedLine> lines, long? target = null) =>
            new(new DateOnly(2024, 2, 29), 1, 2, null, lines, target);
    }

    [Theory]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, true, true, false, true)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, false, true, true, true)]
    public async Task Baseline_requires_current_read_and_the_requested_write_or_post_grant(
        bool read, bool write, bool post, bool posting, bool allowed)
    {
        const string path = "/api/v1/goods-receipts/9007199254740993";
        using var fixture = Open("web3-v1", "receipt-get-draft-response");
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        var detail = JsonNode.Parse(fixture.RootElement.GetRawText())!;
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, uri) => Task.FromResult(uri switch
        {
            CapabilityRoute => SessionClientTests.Ok(JsonSerializer.Serialize(new { read, write, post })),
            path => SessionClientTests.Json(detail.ToJsonString()),
            _ => SessionClientTests.Default(uri)
        }), requests));
        var session = await Login(client);
        var api = Assert.IsAssignableFrom<IReceiptWriteApi>(client);
        requests.Clear();

        var baseline = await api.ReadReceiptWriteBaselineAsync(session, ReceiptId, posting, Token);
        Assert.Equal(allowed, baseline.Authorized);
        Assert.Equal(allowed ? new[] { CapabilityRoute, path } : [CapabilityRoute], requests.Select(request => request.Path));
        if (!allowed)
        {
            Assert.Null(baseline.Current);
            return;
        }

        Assert.Equal("AAAAAAAAAAI=", baseline.Current?.Version);
        detail["data"]!["receiptId"] = "7";
        var error = await Assert.ThrowsAsync<ClientApiException>(() =>
            api.ReadReceiptWriteBaselineAsync(session, ReceiptId, posting, Token));
        Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
    }

    [Fact]
    public async Task Admission_rejects_when_read_permission_is_revoked_after_the_baseline()
    {
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        bool read = true;
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, route) => Task.FromResult(route switch
        {
            CapabilityRoute => SessionClientTests.Ok(JsonSerializer.Serialize(new { read, write = true, post = false })),
            _ => SessionClientTests.Default(route)
        }), requests));
        var session = await Login(client);
        var api = Assert.IsAssignableFrom<IReceiptWriteApi>(client);
        var baseline = await api.ReadReceiptWriteBaselineAsync(session, null, posting: false, Token);
        Assert.True(baseline.Authorized);
        var submission = new ReceiptSubmission(new DateOnly(2024, 2, 29), 1, 2, null, [new(Guid.NewGuid(), 7, 1, 2)]);
        var intent = api.PrepareReceiptWrite(session, Guid.NewGuid(), submission);

        read = false;
        requests.Clear();
        var admitted = await ((IOperationAdmissionPolicy)client).AdmitAsync(session, intent.Identity, false, Token);

        Assert.Null(admitted);
        Assert.Equal(CapabilityRoute, Assert.Single(requests).Path);
    }

    [Fact]
    public async Task Missing_web5_context_returns_unverified_context_without_a_legacy_probe()
    {
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        using var client = new SessionClient(_ => new SessionClientTests.Script((_, route) => Task.FromResult(route switch
        {
            CapabilityRoute => SessionClientTests.Ok("""{"read":true,"write":true,"post":true}"""),
            ContextRoute => SessionClientTests.Json(
                """{"error":{"code":"Operation.Unavailable","message":"Unavailable","details":[],"correlationId":"test"}}""",
                System.Net.HttpStatusCode.ServiceUnavailable),
            _ => SessionClientTests.Default(route)
        }), requests));
        var session = await Login(client);
        requests.Clear();

        var context = await ((IReceiptWriteApi)client).ReadReceiptWriteContextAsync(session, Token);

        Assert.Null(context.Operation);
        Assert.Equal(new[] { CapabilityRoute, ContextRoute }, requests.Select(request => request.Path));
    }

    [Theory]
    [InlineData("receipt-create", "POST", "/api/v1/goods-receipts")]
    [InlineData("receipt-update", "PUT", "/api/v1/goods-receipts/9007199254740993/draft")]
    [InlineData("receipt-post", "POST", "/api/v1/goods-receipts/9007199254740993/post")]
    public async Task Mutation_uses_exact_route_and_headers_then_reads_typed_web5_evidence(
        string name, string method, string mutationRoute)
    {
        using var fixture = Open("web5-resolution-v1", name + "-committed");
        using var intentFixture = Open("web4-v1", name + "-intent");
        using var requestFixture = Open("web4-v1", name + "-request");
        var intentData = intentFixture.RootElement;
        var wireBody = intentData.GetProperty("body");
        var epoch = fixture.RootElement.GetProperty("data").GetProperty("deploymentEpoch").GetGuid();
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        PendingOperation? pending = null;
        using var client = new SessionClient(_ => new SessionClientTests.Script(async (request, path) =>
        {
            if (path == CapabilityRoute)
                return SessionClientTests.Ok("""{"read":true,"write":true,"post":true}""");
            if (path == ContextRoute)
                return SessionClientTests.Ok($$"""{"contractVersion":"web5-resolution-v1","deploymentEpoch":"{{epoch:D}}","actorUserId":1,"sameKeyResendEnabled":false}""");
            if (path == mutationRoute)
            {
                Assert.Equal(method, request.Method.Method);
                Assert.Equal(pending!.OperationId.ToString("D"), Assert.Single(request.Headers.GetValues("Idempotency-Key")));
                Assert.Equal(epoch.ToString("D"), Assert.Single(request.Headers.GetValues("X-MyDmsVn-Deployment-Epoch")));
                Assert.False(request.Headers.Contains("X-MyDmsVn-Master-Write"));
                using var body = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(Token));
                Assert.True(JsonElement.DeepEquals(requestFixture.RootElement, body.RootElement));
                return SessionClientTests.Ok("{}");
            }
            if (path == $"/api/v2/operations/{pending?.OperationId:D}/resolution")
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal(pending!.Fingerprint, Assert.Single(request.Headers.GetValues("X-MyDmsVn-Operation-Fingerprint")));
                var resolution = JsonNode.Parse(fixture.RootElement.GetRawText())!;
                resolution["data"]!["actorUserId"] = 1;
                resolution["data"]!["operationId"] = pending.OperationId.ToString("D");
                return SessionClientTests.Json(resolution.ToJsonString());
            }
            return SessionClientTests.Default(path);
        }, requests));

        var session = await Login(client);
        var api = Assert.IsAssignableFrom<IReceiptWriteApi>(client);
        requests.Clear();
        var context = await api.ReadReceiptWriteContextAsync(session, Token);
        Assert.Equal(epoch, context.Operation?.DeploymentEpoch);
        Assert.True(context.CanRead && context.CanWrite && context.CanPost);
        Assert.Equal(new[] { CapabilityRoute, ContextRoute }, requests.Select(request => request.Path));
        requests.Clear();

        WriteIntent intent;
        byte[] bodyBytes;
        if (name == "receipt-post")
        {
            var version = wireBody.GetProperty("expectedVersion").GetString()!;
            intent = api.PrepareReceiptPost(session, epoch, ReceiptId, version);
            bodyBytes = ReceiptWriteCodec.EncodePost(ReceiptId, version).Request;
        }
        else
        {
            var submission = Submission(intentData, wireBody);
            intent = api.PrepareReceiptWrite(session, epoch, submission);
            bodyBytes = ReceiptWriteCodec.Encode(submission).Request;
        }
        pending = intent.Identity;
        Assert.Equal(intentData.GetProperty("operationKind").GetString(), pending.Kind);
        Assert.Equal(fixture.RootElement.GetProperty("data").GetProperty("requestFingerprint").GetString(), pending.Fingerprint);

        var evidence = await ((IOperationMutationApi)client).DispatchOnceAsync(session, pending, bodyBytes, intent.OriginalVersion, Token);

        Assert.Equal(new[] { mutationRoute, $"/api/v2/operations/{pending.OperationId:D}/resolution" },
            requests.Select(request => request.Path));
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(pending, evidence?.Identity);
        if (name == "receipt-post")
        {
            var posted = Assert.IsType<GoodsReceiptPostResult>(evidence?.ReceiptPost);
            Assert.Equal(ReceiptId, posted.ReceiptId);
            Assert.Equal(new DateTimeOffset(2026, 11, 1, 2, 3, 4, TimeSpan.Zero).AddTicks(1234567), posted.PostedAtUtc);
            Assert.Null(evidence!.Receipt);
        }
        else
        {
            var receipt = Assert.IsType<MyDmsVn.Client.Core.Reads.ReceiptDetail>(evidence?.Receipt);
            Assert.Equal(ReceiptId, receipt.ReceiptId);
            Assert.Equal(name == "receipt-create" ? "AAAAAAAAAAE=" : "AAAAAAAAAAI=", receipt.Version);
            Assert.Equal(name == "receipt-create" ? new[] { 7, 8 } : [8, 7], receipt.Lines.Select(line => line.ProductId));
            Assert.Null(evidence!.ReceiptPost);
        }
    }

    [Theory]
    [InlineData("version", "AAAAAAAAAAI=")]
    [InlineData("status", "Draft")]
    [InlineData("postedAtUtc", "2026-11-01T02:03:04.1234567+00:00")]
    public void Malformed_post_result_cannot_supply_terminal_evidence(string member, string value)
    {
        using var fixture = Open("web5-resolution-v1", "receipt-post-committed");
        var payload = JsonNode.Parse(fixture.RootElement.GetProperty("data").GetRawText())!;
        var pending = new PendingOperation("https://receipt.example", "web5-resolution-v1",
            Guid.Parse(payload["deploymentEpoch"]!.GetValue<string>()), 42,
            Guid.Parse(payload["operationId"]!.GetValue<string>()), payload["requestFingerprint"]!.GetValue<string>(),
            "Receipt.Post", "POST", "/api/v1/goods-receipts/{receiptId}/post", ReceiptId);
        payload["outcome"]!["data"]![member] = value;

        Assert.Throws<JsonException>(() => OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(payload), pending));
    }

    private static Task<SessionSnapshot> Login(SessionClient client) =>
        client.LoginAsync(ConnectionProfile.Create("Receipt", "https://receipt.example"), "alice", "test", Token);

    private static ReceiptSubmission Submission(JsonElement intent, JsonElement body)
    {
        var lines = body.GetProperty("lines").EnumerateArray().Select(line =>
            new ReceiptSubmittedLine(Guid.NewGuid(), line.GetProperty("productId").GetInt32(),
                decimal.Parse(line.GetProperty("quantity").GetString()!, CultureInfo.InvariantCulture),
                decimal.Parse(line.GetProperty("unitCost").GetString()!, CultureInfo.InvariantCulture))).ToArray();
        var target = intent.GetProperty("requestTargetId").GetString();
        return new ReceiptSubmission(DateOnly.ParseExact(body.GetProperty("receiptDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            body.GetProperty("warehouseId").GetInt32(), body.GetProperty("employeeId").GetInt32(),
            body.TryGetProperty("note", out var note) ? note.GetString() : null, lines,
            target is null ? null : long.Parse(target, CultureInfo.InvariantCulture),
            body.TryGetProperty("expectedVersion", out var version) ? version.GetString() : null);
    }

    private static JsonDocument Open(string suite, string name) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", suite, name + ".json")));
}
