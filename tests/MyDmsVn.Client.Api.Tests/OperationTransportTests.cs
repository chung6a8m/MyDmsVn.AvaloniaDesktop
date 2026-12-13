using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.Operations;
using MyDmsVn.Client.Api.Sales;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Tests;

public sealed class OperationTransportTests
{
    private const string Origin = "https://dev.example";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("sales-create")]
    [InlineData("sales-update")]
    [InlineData("sales-post")]
    [InlineData("receipt-create")]
    [InlineData("receipt-update")]
    [InlineData("receipt-post")]
    public async Task Counts_exact_recovery_GETs_for_all_document_kinds(string kind)
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var payload = Fixture($"{kind}-committed");
        var pending = Identity(payload);
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"{Origin}/api/v2/operations/{pending.OperationId:D}/resolution", request.RequestUri!.AbsoluteUri);
            Assert.Equal(pending.DeploymentEpoch.ToString("D"), Assert.Single(request.Headers.GetValues("X-MyDmsVn-Deployment-Epoch")));
            Assert.Equal(pending.Fingerprint, Assert.Single(request.Headers.GetValues("X-MyDmsVn-Operation-Fingerprint")));
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Null(request.Content);
            return Task.FromResult(SessionClientTests.Json(payload.ToJsonString()));
        };
        var session = await Login(client);
        var evidence = await ((IOperationRecoveryApi)client).ReadOutcomeAsync(session, pending, Token);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(pending, evidence?.Identity);
        Assert.True(evidence?.ResultId > 0);
        Assert.Equal(1, handler.OperationCalls);
    }

    [Fact]
    public async Task Sales_post_uses_pinned_request_body_and_fingerprint()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        var expected = Identity(Fixture("sales-post-committed"));
        var api = Assert.IsAssignableFrom<ISalesPostApi>(client);
        var intent = api.PrepareSalesPost(session, expected.DeploymentEpoch, long.MaxValue, "AAAAAAAAAAI=");

        Assert.Equal(expected with { OperationId = intent.Identity.OperationId }, intent.Identity);
        Assert.Equal("AAAAAAAAAAI=", intent.OriginalVersion);

        var (request, fingerprint) = SalesWriteCodec.EncodePost(long.MaxValue, "AAAAAAAAAAI=");
        using var actual = JsonDocument.Parse(request);
        using var pinned = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "web4-v1", "sales-post-request.json")));
        Assert.True(JsonElement.DeepEquals(pinned.RootElement, actual.RootElement));
        Assert.Equal(expected.Fingerprint, fingerprint);
        Assert.Throws<ArgumentOutOfRangeException>(() => api.PrepareSalesPost(session, expected.DeploymentEpoch, 0, "AAAAAAAAAAI="));
        Assert.Throws<ArgumentException>(() => api.PrepareSalesPost(session, expected.DeploymentEpoch, long.MaxValue, "AA=="));
    }

    [Fact]
    public void Committed_sales_post_exposes_the_server_posted_timestamp_and_version()
    {
        var payload = Fixture("sales-post-committed");
        var evidence = Decode(payload, Identity(payload));
        var posted = Assert.IsType<SalesPostReceipt>(evidence?.SalesPost);
        Assert.Equal(long.MaxValue, posted.SaleId);
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 3, 0, 0, TimeSpan.Zero), posted.PostedAtUtc);
        Assert.Equal("AAAAAAAAAAM=", posted.Version);
    }

    [Theory]
    [InlineData("status", "Draft")]
    [InlineData("postedAtUtc", "2026-10-31T03:00:00+00:00")]
    [InlineData("version", "AA==")]
    [InlineData("saleId", 7)]
    public void Malformed_sales_post_original_result_cannot_be_terminal(string member, object value)
    {
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        payload["data"]!["outcome"]!["data"]![member] = JsonValue.Create(value);
        Assert.Throws<JsonException>(() => Decode(payload, pending));
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task Sales_post_baseline_reads_the_exact_sale_only_with_a_fresh_read_and_post_grant(
        bool readGranted, bool postGranted, bool authorized)
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        handler.GrantRead = readGranted;
        handler.GrantPost = postGranted;
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/sales-receipts/9223372036854775807", request.RequestUri!.AbsolutePath);
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "web2-v1", "sales-get-draft-response.json");
            return Task.FromResult(SessionClientTests.Json(File.ReadAllText(file)));
        };

        var api = Assert.IsAssignableFrom<ISalesPostApi>(client);
        var baseline = await api.ReadSalesPostBaselineAsync(session, long.MaxValue, Token);
        Assert.Equal(authorized, baseline.Authorized);
        Assert.Equal(authorized ? 1 : 0, handler.OperationCalls);
        if (authorized)
            Assert.Equal("AAAAAAAAAAI=", baseline.Current?.Version);
    }

    [Fact]
    public void Committed_sales_draft_exposes_original_version_and_ordered_identity()
    {
        var payload = Fixture("sales-update-committed");
        var evidence = Decode(payload, Identity(payload));
        var sale = Assert.IsType<MyDmsVn.Client.Core.Reads.SaleDetail>(evidence?.Sale);
        Assert.Equal("AAAAAAAAAAI=", sale.Version);
        Assert.Equal(new[] { 9007199254740993L, 9007199254740994L, long.MaxValue },
            sale.Lines.Select(line => line.SaleLineId));
        Assert.All(sale.Lines, line => Assert.Equal(104, line.ProductId));
        Assert.True(sale.Lines[2].IsGift);
        Assert.Equal(0.0001m, sale.Lines[1].Quantity);
        Assert.Equal(2.5001m, sale.TotalAmount);
    }

    [Theory]
    [InlineData("isGift", null)]
    [InlineData("unitPrice", 3)]
    [InlineData("saleLineId", "9007199254740993")]
    [InlineData("lineNo", 2)]
    [InlineData("lineAmount", "6.0000")]
    public void Invalid_committed_sales_line_cannot_settle(string member, object? value)
    {
        var payload = Fixture("sales-update-committed");
        var pending = Identity(payload);
        payload["data"]!["outcome"]!["data"]!["lines"]![2]![member] = JsonValue.Create(value);
        Assert.Throws<JsonException>(() => Decode(payload, pending));
    }

    [Theory]
    [InlineData("not-executed", OperationOutcomeState.CertifiedNotExecuted)]
    [InlineData("indeterminate", OperationOutcomeState.Unknown)]
    [InlineData("result-expired", OperationOutcomeState.Unknown)]
    [InlineData("result-unavailable", OperationOutcomeState.Unknown)]
    public void Non_commit_states_have_no_result_and_only_certificate_when_certified(string state, OperationOutcomeState expected)
    {
        var payload = Fixture($"sales-update-{state}");
        var evidence = Decode(payload, Identity(payload));
        Assert.Equal(expected, evidence?.State);
        Assert.Null(evidence?.ResultId);
        if (expected == OperationOutcomeState.CertifiedNotExecuted)
            Assert.Equal("2026-11-02T09:10:11.1234567Z", evidence?.Certificate?.DecidedAtUtc);
        else
            Assert.Null(evidence?.Certificate);
    }

    [Theory]
    [InlineData("actorUserId", 43)]
    [InlineData("operationKind", "Sales.Create")]
    [InlineData("operationId", "bbbbbbbb-bbbb-4ccc-8ddd-eeeeeeeeeeee")]
    [InlineData("deploymentEpoch", "22222222-2222-4333-8444-555555555555")]
    [InlineData("routeScope", "/api/v1/sales-receipts")]
    [InlineData("requestFingerprint", "02dd986466df1b938b3a1304543b17d1bfbea182b2096713e4ab72397929029d")]
    [InlineData("requestTargetId", "7")]
    [InlineData("contractVersion", "web4-v1")]
    public void Mismatched_identity_cannot_produce_terminal_evidence(string member, object value)
    {
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        payload["data"]![member] = JsonValue.Create(value);
        Assert.Null(Decode(payload, pending));
    }

    [Fact]
    public void A_truncated_original_outcome_is_not_terminal()
    {
        var payload = Fixture("sales-create-committed");
        var pending = Identity(payload);
        var original = payload["data"]!["outcome"]!["data"]!.AsObject();
        original.Remove("version");
        Assert.Throws<JsonException>(() => Decode(payload, pending));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(503)]
    public async Task Mutation_error_is_one_wire_attempt_without_refresh_or_replay(int status)
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var pending = Identity(Fixture("sales-post-committed"));
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal($"{Origin}/api/v1/sales-receipts/9223372036854775807/post", request.RequestUri!.AbsoluteUri);
            Assert.Equal(pending.OperationId.ToString("D"), Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            Assert.Equal(pending.DeploymentEpoch.ToString("D"), Assert.Single(request.Headers.GetValues("X-MyDmsVn-Deployment-Epoch")));
            Assert.Equal(Origin, Assert.Single(request.Headers.GetValues("Origin")));
            Assert.False(request.Headers.Contains("X-MyDmsVn-Operation-Fingerprint"));
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
        };
        var session = await Login(client);
        var error = await Assert.ThrowsAsync<ClientApiException>(() => ((IOperationMutationApi)client)
            .DispatchOnceAsync(session, pending, "{}"u8.ToArray(), null, Token));
        Assert.Equal(status, error.HttpStatus);
        Assert.Equal(1, handler.OperationCalls);
        Assert.Equal(0, handler.RefreshCalls);
    }

    [Fact]
    public async Task A_response_from_an_old_session_cannot_become_recovery_evidence()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        var session = await Login(client);
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Handler = async (_, _) =>
        {
            received.SetResult();
            await release.Task.WaitAsync(Token);
            return SessionClientTests.Json(payload.ToJsonString());
        };
        var read = ((IOperationRecoveryApi)client).ReadOutcomeAsync(session, pending, Token);
        await received.Task.WaitAsync(Token);
        await client.LogoutAsync(Token);
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await read);
    }

    [Fact]
    public async Task A_successful_ACK_is_followed_by_exact_read_and_never_another_mutation()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        List<HttpMethod> requests = [];
        handler.Handler = async (request, token) =>
        {
            requests.Add(request.Method);
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(token);
                Assert.Equal("""{"expectedVersion":"AAAAAAAAAAI="}""", body);
                return SessionClientTests.Ok("""{"saleId":"9223372036854775807"}""");
            }
            return SessionClientTests.Json(payload.ToJsonString());
        };
        var session = await Login(client);
        var (body, fingerprint) = SalesWriteCodec.EncodePost(long.MaxValue, "AAAAAAAAAAI=");
        Assert.Equal(pending.Fingerprint, fingerprint);
        var evidence = await ((IOperationMutationApi)client)
            .DispatchOnceAsync(session, pending, body, "AAAAAAAAAAI=", Token);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal("AAAAAAAAAAM=", evidence?.SalesPost?.Version);
        Assert.Equal<HttpMethod>([HttpMethod.Post, HttpMethod.Get], requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_and_timeout_each_make_one_mutation_attempt(bool timeout)
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler, timeout ? TimeSpan.FromMilliseconds(500) : null);
        var session = await Login(client);
        var pending = Identity(Fixture("sales-post-committed"));
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Handler = async (_, token) =>
        {
            arrived.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Expected cancellation.");
        };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var mutation = ((IOperationMutationApi)client)
            .DispatchOnceAsync(session, pending, "{}"u8.ToArray(), null, cancellation.Token);
        await arrived.Task.WaitAsync(Token);
        if (timeout)
        {
            var error = await Assert.ThrowsAsync<ClientApiException>(async () => await mutation);
            Assert.Equal(ApiFailure.Timeout, error.Failure);
        }
        else
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await mutation);
        }
        Assert.Equal(1, handler.OperationCalls);
        Assert.Equal(0, handler.RefreshCalls);
    }

    [Fact]
    public async Task Web4_status_uses_its_original_actor_epoch_context_and_v1_status_route()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var pending = Identity(Fixture("sales-post-committed")) with { Protocol = "web4-v1" };
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "web4-v1");
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            string file;
            if (request.RequestUri!.AbsolutePath == "/api/v1/operations/context")
                file = "context-response.json";
            else
            {
                Assert.Equal($"/api/v1/operations/{pending.OperationId:D}", request.RequestUri!.AbsolutePath);
                Assert.Equal(pending.Fingerprint, Assert.Single(request.Headers.GetValues("X-MyDmsVn-Operation-Fingerprint")));
                file = "sales-post-status.json";
            }
            return Task.FromResult(SessionClientTests.Json(File.ReadAllText(Path.Combine(fixtureRoot, file))));
        };
        var session = await Login(client);
        var evidence = await ((IOperationRecoveryApi)client).ReadOutcomeAsync(session, pending, Token);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(pending, evidence?.Identity);
        Assert.Equal(2, handler.OperationCalls);
    }

    [Fact]
    public async Task Recovery_from_a_different_actor_or_unresolved_readback_never_queries_a_server()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        var pending = Identity(Fixture("sales-post-committed"));
        IOperationRecoveryApi recovery = client;
        Assert.Null(await recovery.ReadOutcomeAsync(session, pending with { ActorUserId = 43 }, Token));
        Assert.Null(await recovery.ReadOutcomeAsync(session, pending with { Protocol = "readback" }, Token));
        Assert.Equal(0, handler.OperationCalls);
    }

    [Fact]
    public async Task An_explicit_recovery_read_can_refresh_and_retry_only_its_GET()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Task.FromResult(handler.RefreshCalls == 0
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : SessionClientTests.Json(payload.ToJsonString()));
        };
        var evidence = await ((IOperationRecoveryApi)client).ReadOutcomeAsync(session, pending, Token);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(2, handler.OperationCalls);
        Assert.Equal(1, handler.RefreshCalls);
        Assert.Equal(session.Generation, client.Current?.Generation);
    }

    [Fact]
    public async Task Catalog_transport_sends_the_original_version_and_requires_typed_master_evidence()
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var pending = MasterPending();
        var terminal = MasterPayload(pending, "COMMITTED");
        terminal["data"]!["resultId"] = 7;
        handler.Handler = (request, _) =>
        {
            Assert.Equal("master-write-v1", Assert.Single(request.Headers.GetValues("X-MyDmsVn-Master-Write")));
            Assert.Equal(pending.Fingerprint, Assert.Single(request.Headers.GetValues("X-MyDmsVn-Operation-Fingerprint")));
            if (request.Method == HttpMethod.Put)
            {
                Assert.Equal("/api/v1/catalog/products/7", request.RequestUri!.AbsolutePath);
                Assert.Equal("AAAAAAAAAAE=", Assert.Single(request.Headers.GetValues("X-MyDmsVn-Catalog-RowVersion")));
                Assert.Equal(Origin, Assert.Single(request.Headers.GetValues("Origin")));
                return Task.FromResult(SessionClientTests.Ok("""{"id":7}"""));
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.False(request.Headers.Contains("X-MyDmsVn-Catalog-RowVersion"));
            return Task.FromResult(SessionClientTests.Json(terminal.ToJsonString()));
        };
        var session = await Login(client);
        var evidence = await ((IOperationMutationApi)client)
            .DispatchOnceAsync(session, pending, "{}"u8.ToArray(), "AAAAAAAAAAE=", Token);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(7, evidence?.ResultId);
        Assert.Equal(2, handler.OperationCalls);
    }

    [Fact]
    public void Master_result_needs_the_exact_target_and_conflict_certificate()
    {
        var pending = MasterPending();
        var payload = MasterPayload(pending, "COMMITTED");
        payload["data"]!["resultId"] = 8;
        Assert.Equal(OperationOutcomeState.Unknown, Decode(payload, pending)?.State);

        payload["data"]!["resultId"] = null;
        payload["data"]!["state"] = "NOT_EXECUTED";
        payload["data"]!["rejectionCode"] = "Catalog.ConcurrencyConflict";
        payload["data"]!["terminal"] = JsonNode.Parse("""
            {"decisionId":"77777777-7777-4777-8777-777777777777","caseId":"wrong","decidedAtUtc":"2026-11-02T09:10:11.1234567Z"}
            """);
        Assert.Null(Decode(payload, pending));
        payload["data"]!["terminal"]!["caseId"] = $"rv-conflict-{pending.OperationId:D}";
        var evidence = Decode(payload, pending);
        Assert.Equal(OperationOutcomeState.CertifiedNotExecuted, evidence?.State);
        Assert.Equal("Catalog.ConcurrencyConflict", evidence?.Certificate?.RejectionCode);
    }

    [Theory]
    [InlineData("Security.Role.SetActive", true, true, "Security.RevisionConflict", true)]
    [InlineData("Security.Role.Import", true, true, "Security.RevisionConflict", true)]
    [InlineData("Security.User.Update", true, true, null, false)]
    [InlineData("Security.Role.SetActive", false, true, "Security.RevisionConflict", false)]
    [InlineData("Security.Role.SetActive", true, false, "Security.RevisionConflict", false)]
    [InlineData("Security.Role.Create", true, true, "Security.RevisionConflict", false)]
    [InlineData("Security.Role.Unknown", true, true, "Security.RevisionConflict", false)]
    [InlineData("Catalog.products.Update", true, true, "Security.RevisionConflict", false)]
    public void Security_conflict_requires_a_versioned_kind_and_exact_terminal_identity(
        string kind, bool exactCase, bool exactProof, string? rejectionCode, bool accepted)
    {
        var pending = MasterPending() with
        {
            Kind = kind, Method = "POST", TargetId = kind == "Security.Role.Create" ? null : 7,
            RouteScope = kind == "Security.Role.Import" ? "/api/v1/security/import/apply" : "/api/v1/security/mutations"
        };
        var payload = MasterPayload(pending, "NOT_EXECUTED");
        var data = payload["data"]!;
        data["rejectionCode"] = rejectionCode;
        data["terminal"] = new JsonObject
        {
            ["decisionId"] = "77777777-7777-4777-8777-777777777777",
            ["caseId"] = exactCase ? $"security-conflict-{pending.OperationId:D}" : $"rv-conflict-{pending.OperationId:D}",
            ["decidedAtUtc"] = "2026-11-02T09:10:11.1234567Z"
        };
        if (!exactProof)
            data["requestFingerprint"] = new string(pending.Fingerprint[0] == 'a' ? 'b' : 'a', 64);

        var evidence = Decode(payload, pending);
        Assert.Equal(accepted ? OperationOutcomeState.CertifiedNotExecuted : null, evidence?.State);
        Assert.Equal(accepted ? "Security.RevisionConflict" : null, evidence?.Certificate?.RejectionCode);
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, false)]
    public async Task Preflight_binds_a_fresh_document_grant_and_current_epoch(bool readGranted, bool postGranted,
        bool matchesEpoch, bool admitted)
    {
        using var handler = new OperationsHandler { GrantPost = true };
        using var client = new SessionClient(_ => handler);
        var pending = Identity(Fixture("sales-post-committed"));
        var context = Fixture("context-response");
        if (!matchesEpoch)
            context["data"]!["deploymentEpoch"] = Guid.NewGuid().ToString("D");
        handler.Handler = (request, _) =>
        {
            Assert.Equal("/api/v2/operations/context", request.RequestUri!.AbsolutePath);
            return Task.FromResult(SessionClientTests.Json(context.ToJsonString()));
        };
        var session = await Login(client);
        handler.GrantRead = readGranted;
        handler.GrantPost = postGranted;
        var admittedSession = await ((IOperationAdmissionPolicy)client).AdmitAsync(session, pending, false, Token);
        if (admitted)
            Assert.Same(session, admittedSession);
        else
            Assert.Null(admittedSession);
    }

    [Fact]
    public async Task Expired_admission_refreshes_the_lease_before_the_first_mutation()
    {
        using var handler = new OperationsHandler { GrantPost = true };
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        var payload = Fixture("sales-post-committed");
        var pending = Identity(payload);
        List<HttpMethod> methods = [];
        handler.Handler = (request, _) =>
        {
            methods.Add(request.Method);
            if (request.RequestUri!.AbsolutePath == "/api/v2/operations/context")
                return Task.FromResult(handler.RefreshCalls == 0
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : SessionClientTests.Json(Fixture("context-response").ToJsonString()));
            return Task.FromResult(SessionClientTests.Json(payload.ToJsonString()));
        };

        var admitted = await ((IOperationAdmissionPolicy)client).AdmitAsync(session, pending, false, Token);
        Assert.NotNull(admitted);
        Assert.NotSame(session, admitted);
        Assert.Same(client.Current, admitted);
        Assert.Equal(session.Generation, admitted.Generation);
        Assert.Equal(1, handler.RefreshCalls);
        Assert.Equal<HttpMethod>([HttpMethod.Get, HttpMethod.Get], methods);

        IOperationMutationApi mutation = client;
        var body = """{"expectedVersion":"AAAAAAAAAAE="}"""u8.ToArray();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => mutation.DispatchOnceAsync(session, pending, body, "AAAAAAAAAAE=", Token));
        await mutation.DispatchOnceAsync(admitted, pending, body, "AAAAAAAAAAE=", Token);
        Assert.Equal<HttpMethod>([HttpMethod.Get, HttpMethod.Get, HttpMethod.Post, HttpMethod.Get], methods);
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public async Task Master_preflight_requires_kind_concurrency_and_current_feature_grant(
        bool kindSupported, bool concurrency, bool granted, bool expected)
    {
        using var handler = new OperationsHandler();
        using var client = new SessionClient(_ => handler);
        var session = await Login(client);
        var pending = MasterPending();
        var context = new JsonObject
        {
            ["data"] = new JsonObject
            {
                ["contractVersion"] = "master-write-v1", ["actorUserId"] = pending.ActorUserId,
                ["deploymentEpoch"] = pending.DeploymentEpoch.ToString("D"), ["certifiedNotExecuted"] = true,
                ["supportedKinds"] = new JsonArray(kindSupported ? pending.Kind : "Catalog.products.Create"),
                ["catalogConcurrency"] = concurrency ? "catalog-rowversion-v1" : null
            }
        };
        handler.Handler = (request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v2/operations/context", request.RequestUri!.AbsolutePath);
            Assert.Equal("master-write-v1", Assert.Single(request.Headers.GetValues("X-MyDmsVn-Master-Write")));
            return Task.FromResult(SessionClientTests.Json(context.ToJsonString()));
        };
        var admitted = await ((IOperationAdmissionPolicy)client).AdmitAsync(session, pending, granted, Token);
        Assert.Equal(expected, admitted is not null);
        Assert.Equal(1, handler.OperationCalls);
    }

    private static PendingOperation MasterPending() => Identity(Fixture("sales-post-committed")) with
    {
        Protocol = "master-write-v1", Kind = "Catalog.products.Update", Method = "PUT",
        RouteScope = "/api/v1/catalog/products/{id}", TargetId = 7
    };

    private static JsonNode MasterPayload(PendingOperation pending, string state) => new JsonObject
    {
        ["data"] = new JsonObject
        {
            ["contractVersion"] = pending.Protocol, ["actorUserId"] = pending.ActorUserId,
            ["deploymentEpoch"] = pending.DeploymentEpoch.ToString("D"), ["operationId"] = pending.OperationId.ToString("D"),
            ["operationKind"] = pending.Kind, ["method"] = pending.Method, ["routeScope"] = pending.RouteScope,
            ["requestTargetId"] = pending.TargetId, ["requestFingerprint"] = pending.Fingerprint, ["state"] = state
        }
    };

    private static Task<SessionSnapshot> Login(SessionClient client) =>
        client.LoginAsync(ConnectionProfile.Create("Test", Origin), "synthetic", "inert", Token);

    private static JsonNode Fixture(string scenario) => JsonNode.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "web5-resolution-v1", scenario + ".json")))!;

    private static PendingOperation Identity(JsonNode envelope)
    {
        var data = envelope["data"]!;
        var target = data["requestTargetId"]?.GetValue<string>();
        return new PendingOperation(Origin, data["contractVersion"]!.GetValue<string>(),
            Guid.Parse(data["deploymentEpoch"]!.GetValue<string>()), data["actorUserId"]!.GetValue<int>(),
            Guid.Parse(data["operationId"]!.GetValue<string>()), data["requestFingerprint"]!.GetValue<string>(),
            data["operationKind"]!.GetValue<string>(), data["method"]!.GetValue<string>(),
            data["routeScope"]!.GetValue<string>(), target is null ? null : long.Parse(target));
    }

    private static OperationEvidence? Decode(JsonNode payload, PendingOperation pending)
    {
        using var json = JsonDocument.Parse(payload.ToJsonString());
        return OperationEvidenceCodec.Read(AuthCodec.Data(json.RootElement), pending);
    }

    private sealed class OperationsHandler : HttpMessageHandler
    {
        public int OperationCalls { get; private set; }
        public int RefreshCalls { get; private set; }
        public bool GrantRead { get; set; } = true;
        public bool GrantPost { get; set; }
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } =
            (_, _) => throw new InvalidOperationException("Unexpected operation request.");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/auth/refresh")
                RefreshCalls++;
            if (path is "/api/v1/auth/login" or "/api/v1/auth/refresh")
                return Task.FromResult(SessionClientTests.Ok("""
                    {"accessToken":"token-test","expiresAtUtc":"2030-01-01T00:00:00Z",
                    "user":{"userId":42,"username":"synthetic","displayName":"Synthetic user"}}
                    """));
            if (path == "/api/v1/auth/me")
                return Task.FromResult(SessionClientTests.Ok(
                    """{"userId":42,"username":"synthetic","displayName":"Synthetic user"}"""));
            if (path == "/api/v1/auth/capabilities")
                return Task.FromResult(SessionClientTests.Ok(JsonSerializer.Serialize(new { read = GrantRead, post = GrantPost })));
            if (path.StartsWith("/api/v1/auth/", StringComparison.Ordinal))
                return Task.FromResult(SessionClientTests.Default(path + request.RequestUri.Query));
            OperationCalls++;
            return Handler(request, cancellationToken);
        }
    }
}
