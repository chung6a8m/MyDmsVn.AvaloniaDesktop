using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.Core.Capabilities;

namespace MyDmsVn.Client.Api.Tests;

public sealed class SessionClientTests
{
    private const string Auth = "/api/v1/auth/";
    private const string RefreshCookie = "__Host-mydmsvn-rt";
    private static readonly ConnectionProfile Profile = ConnectionProfile.Create("dev", "https://EXAMPLE.test:443/");
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("http://example.test")]
    [InlineData("https://example.test/api/..")]
    [InlineData("https://actor@example.test")]
    [InlineData("https://example.test/?")]
    [InlineData("https://example.test#")]
    [InlineData("https://example.test\\")]
    public void ProfilesRequireAnHttpsOrigin(string input)
    {
        Assert.Throws<ArgumentException>(() => ConnectionProfile.Create("dev", input));
        Assert.Equal("https://example.test", Profile.Origin.GetLeftPart(UriPartial.Authority));
    }

    [Fact]
    public async Task LoginAndLogoutUseExactAuthWireAndSeparateCookieJars()
    {
        var jars = new List<CookieContainer>();
        var requests = new ConcurrentQueue<ObservedRequest>();
        using var client = new SessionClient(jar =>
        {
            jars.Add(jar);
            return new Script((request, path) =>
            {
                if (path == Auth + "login")
                {
                    Assert.Empty(jar.GetCookies(request.RequestUri!));
                    jar.Add(request.RequestUri!, new Cookie(RefreshCookie, "synthetic-cookie", "/")
                    {
                        Secure = true,
                        HttpOnly = true
                    });
                }
                if (path == Auth + "logout")
                    Assert.Equal("synthetic-cookie", jar.GetCookies(request.RequestUri!)[RefreshCookie]?.Value);
                return Task.FromResult(Default(path));
            }, requests);
        });

        await client.LoginAsync(Profile, "alice", "synthetic-secret", TestContext.Current.CancellationToken);
        await client.LogoutAsync(TestContext.Current.CancellationToken);
        await client.LoginAsync(ConnectionProfile.Create("alternate", "https://example.test:8443"), "alice", "again", TestContext.Current.CancellationToken);

        Assert.Collection(jars, _ => { }, _ => { });
        Assert.NotSame(jars[0], jars[1]);
        var posts = requests.Where(r => r.Method == "POST").ToArray();
        Assert.Equal(new[] { Auth + "login", Auth + "logout", Auth + "login" }, posts.Select(x => x.Path));
        Assert.All(posts, x =>
        {
            Assert.Equal("XMLHttpRequest", x.RequestedWith);
            Assert.Null(x.Bearer);
        });
        Assert.Equal("https://example.test", posts[0].Origin);
        Assert.Equal("https://example.test:8443", posts[2].Origin);
        using var login = JsonDocument.Parse(posts[0].Body!);
        Assert.Equal(new[] { "username", "password" }, login.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("synthetic-secret", login.RootElement.GetProperty("password").GetString());
        Assert.Null(posts[1].Body);
        Assert.Equal("token-a", requests.First(x => x.Path == Auth + "me").Bearer);
    }

    [Fact]
    public async Task CommitGuardAllowsTheActiveGenerationAndRejectsRetiredGenerations()
    {
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(Default(path)), new()));
        var token = TestContext.Current.CancellationToken;
        var first = await client.LoginAsync(Profile, "alice", "secret", token);
        int commits = 0;
        Assert.True(client.TryRunIfCurrent(first, () => commits++));

        await client.LogoutAsync(token);
        Assert.False(client.TryRunIfCurrent(first, () => commits++));
        var second = await client.LoginAsync(Profile, "alice", "secret", token);
        Assert.False(client.TryRunIfCurrent(first, () => commits++));
        Assert.False(client.TryRunIfCurrent(second with { Identity = new(99, "other", "Other") }, () => commits++));
        Assert.True(client.TryRunIfCurrent(second, () => commits++));
        Assert.Equal(2, commits);
    }

    [Fact]
    public async Task Concurrent401sShareRefreshAndWaitingCallerCanCancel()
    {
        var entered = NewSignal();
        var release = NewSignal();
        var requests = new ConcurrentQueue<ObservedRequest>();
        using var client = new SessionClient(_ => new Script(async (request, path) =>
        {
            if (path == Auth + "refresh")
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
                return Token("token-b");
            }
            return path == "/read" && request.Headers.Authorization?.Parameter == "token-a"
                ? new(HttpStatusCode.Unauthorized)
                : Default(path);
        }, requests));

        await client.LoginAsync(Profile, "alice", "secret", TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        var canceled = Read(client, cancellation.Token);
        await entered.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
        var first = Read(client, TestContext.Current.CancellationToken);
        var second = Read(client, TestContext.Current.CancellationToken);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceled);
        release.SetResult();
        Assert.Equal(new[] { 7, 7 }, await Task.WhenAll(first, second).WaitAsync(TestTimeout, TestContext.Current.CancellationToken));
        var refresh = Assert.Single(requests, x => x.Path == Auth + "refresh");
        Assert.Equal("POST", refresh.Method);
        Assert.Equal("https://example.test", refresh.Origin);
        Assert.Equal("XMLHttpRequest", refresh.RequestedWith);
        Assert.Null(refresh.Body);
        Assert.Null(refresh.Bearer);
        Assert.Equal(2, requests.Count(x => x.Path == "/read" && x.Bearer == "token-b"));
        Assert.Equal(8, requests.Count(x => x.Path.StartsWith(Auth + "capabilities", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task SwitchFencesLateReadAndRefresh()
    {
        var oldRead = NewSignal();
        var oldRefresh = NewSignal();
        var finishRead = NewSignal();
        var finishRefresh = NewSignal();
        int generation = 0;
        using var client = new SessionClient(_ =>
        {
            int session = Interlocked.Increment(ref generation);
            return new Script(async (_, path) =>
            {
                if (session == 1 && path == "/late")
                {
                    oldRead.SetResult();
                    await finishRead.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
                }
                if (session == 1 && path == "/read")
                    return new(HttpStatusCode.Unauthorized);
                if (session == 1 && path == Auth + "refresh")
                {
                    oldRefresh.SetResult();
                    await finishRefresh.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
                    return Token("stale");
                }
                if (session == 2 && path == Auth + "login")
                    return Token("new", 9, "bob");
                if (session == 2 && path == Auth + "me")
                    return Identity(9, "bob");
                return Default(path);
            }, new());
        });
        await client.LoginAsync(Profile, "alice", "secret", TestContext.Current.CancellationToken);
        long oldGeneration = client.Current!.Generation;
        var staleRead = client.GetAsync("/late", element => element.GetInt32(), TestContext.Current.CancellationToken);
        var staleRefresh = Read(client, TestContext.Current.CancellationToken);
        await Task.WhenAll(oldRead.Task, oldRefresh.Task).WaitAsync(TestTimeout, TestContext.Current.CancellationToken);

        await client.LoginAsync(Profile, "bob", "secret", TestContext.Current.CancellationToken);
        finishRead.SetResult();
        finishRefresh.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await staleRead);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await staleRefresh);
        Assert.True(client.Current!.Generation > oldGeneration);
        Assert.Equal("bob", client.Current.Identity.Username);
    }

    [Fact]
    public async Task LogoutFencesOldSessionAndWaitsForDispatchedRotationBeforeRevoking()
    {
        var entered = NewSignal();
        var release = NewSignal();
        var requests = new ConcurrentQueue<ObservedRequest>();
        using var client = new SessionClient(_ => new Script(async (_, path) =>
        {
            if (path == Auth + "refresh")
            {
                entered.SetResult();
                await release.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
                return Token("rotated");
            }
            return path == "/read" ? new(HttpStatusCode.Unauthorized) : Default(path);
        }, requests));
        await client.LoginAsync(Profile, "alice", "secret", TestContext.Current.CancellationToken);
        var read = Read(client, TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
        var logout = client.LogoutAsync(TestContext.Current.CancellationToken);

        Assert.Null(client.Current);
        Assert.DoesNotContain(requests, x => x.Path == Auth + "logout");
        release.SetResult();
        await logout.WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await read);
        Assert.Null(client.Current);
        Assert.Equal(Auth + "logout", requests.Last().Path);
    }

    [Theory]
    [InlineData(403, ApiFailure.Forbidden)]
    [InlineData(400, ApiFailure.Application)]
    [InlineData(500, ApiFailure.Application)]
    [InlineData(302, ApiFailure.InvalidResponse)]
    public async Task Non401ReadFailuresAreNeverRetried(int status, ApiFailure failure)
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(path == "/read"
            ? Json("""{"error":{"code":"Read.Failed","message":"private","details":[],"correlationId":"test"}}""", (HttpStatusCode)status)
            : Default(path)), requests));
        await client.LoginAsync(Profile, "alice", "secret", TestContext.Current.CancellationToken);
        var error = await Assert.ThrowsAsync<ClientApiException>(async () => await Read(client, TestContext.Current.CancellationToken));
        Assert.Equal(failure, error.Failure);
        Assert.DoesNotContain("private", error.Message);
        Assert.Single(requests, x => x.Path == "/read");
        Assert.DoesNotContain(requests, x => x.Path == Auth + "refresh");
    }

    [Theory]
    [InlineData(400, ApiFailure.InvalidResponse)]
    [InlineData(401, ApiFailure.Unauthorized)]
    [InlineData(403, ApiFailure.Forbidden)]
    public async Task MalformedErrorCannotSupplyASemanticCode(int status, ApiFailure expected)
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(
            path == "/read" ? Json("""{"error":{"code":"Operation.Unavailable","message":"private"}}""",
                (HttpStatusCode)status) : Default(path)), requests));
        var session = await client.LoginAsync(Profile, "alice", "secret", token);

        var error = await Assert.ThrowsAsync<ClientApiException>(() =>
            client.GetAsync("/read", data => data.GetInt32(), token, expectedSnapshot: session));
        Assert.Equal(expected, error.Failure);
        Assert.Equal(status, error.HttpStatus);
        Assert.Null(error.Error);
        Assert.Null(error.Code);
        Assert.DoesNotContain("private", error.ToString());
    }

    [Fact]
    public async Task ApplicationErrorKeepsOrderedIssuesAndCorrelationWithoutLoggingErrorText()
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(path == "/read"
            ? Json("""
                {"error":{"code":"ValidationError","message":"private outer","correlationId":"case_02-report",
                  "details":[{"code":"General","message":"private detail"},{"code":"Invalid","message":"bad value","field":"search"}]}}
                """, HttpStatusCode.BadRequest)
            : Default(path)), requests));
        await client.LoginAsync(Profile, "alice", "secret", token);

        var error = await Assert.ThrowsAsync<ClientApiException>(() => Read(client, token));
        Assert.Equal(ApiFailure.Application, error.Failure);
        var envelope = Assert.IsType<ClientApiError>(error.Error);
        Assert.Equal("ValidationError", envelope.Code);
        Assert.Equal("private outer", envelope.Message);
        Assert.Equal("case_02-report", envelope.CorrelationId);
        Assert.Collection(envelope.Details,
            issue => { Assert.Equal("General", issue.Code); Assert.Null(issue.Field); },
            issue => { Assert.Equal("Invalid", issue.Code); Assert.Equal("search", issue.Field); });
        Assert.DoesNotContain("private", error.ToString());
    }

    [Fact]
    public async Task InvalidSuccessAndCrossOriginRequestsFailClosed()
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(path == "/read"
            ? Ok("""{"quantity":"1","quantity":"2"}""")
            : Default(path)), requests));
        await client.LoginAsync(Profile, "alice", "secret", TestContext.Current.CancellationToken);
        var invalid = await Assert.ThrowsAsync<ClientApiException>(async () => await Read(client, TestContext.Current.CancellationToken));
        Assert.Equal(ApiFailure.InvalidResponse, invalid.Failure);
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetAsync("//other.test/steal", x => x.GetInt32(), TestContext.Current.CancellationToken));
        Assert.DoesNotContain(requests, x => x.Path == "/steal");
    }

    [Fact]
    public async Task LateLoginCannotPublishAndRetirementUsesItsIssuedCookie()
    {
        var entered = NewSignal();
        var finish = NewSignal();
        var revoked = NewSignal();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(jar => new Script(async (request, path) =>
        {
            if (path == Auth + "login")
            {
                entered.SetResult();
                await finish.Task.WaitAsync(TestTimeout, token);
                jar.Add(request.RequestUri!, new Cookie(RefreshCookie, "late-cookie", "/") { Secure = true });
            }
            if (path == Auth + "logout" && jar.GetCookies(request.RequestUri!)[RefreshCookie]?.Value == "late-cookie")
                revoked.SetResult();
            return Default(path);
        }, new()));

        var login = client.LoginAsync(Profile, "alice", "secret", token);
        await entered.Task.WaitAsync(TestTimeout, token);
        var logout = client.LogoutAsync(token);
        Assert.False(revoked.Task.IsCompleted);
        finish.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await login);
        await logout.WaitAsync(TestTimeout, token);
        Assert.True(revoked.Task.IsCompletedSuccessfully);
        Assert.Null(client.Current);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task AnUnauthorizedRefreshOrRetriedReadEndsSessionWithBoundedAttempts(bool rejectRefresh, int reads)
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(
            path == "/read" || (rejectRefresh && path == Auth + "refresh")
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : Default(path)), requests));
        var signedIn = await client.LoginAsync(Profile, "alice", "secret", token);

        var error = await Assert.ThrowsAsync<ClientApiException>(() => Read(client, token));
        Assert.Equal(ApiFailure.Unauthorized, error.Failure);
        Assert.Null(client.Current);
        Assert.Equal(new SessionFault(signedIn.Generation, ApiFailure.Unauthorized), client.LastFault);
        Assert.Equal(reads, requests.Count(x => x.Path == "/read"));
        Assert.Single(requests, x => x.Path == Auth + "refresh");
    }

    [Fact]
    public async Task MissingCapabilityIsUnverifiedAndSessionRemainsReadable()
    {
        var requests = new ConcurrentQueue<ObservedRequest>();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(
            path == Auth + "capabilities?feature=sales"
                ? Json("""{"error":{"code":"NotFound","message":"Unavailable","details":[]}}""", HttpStatusCode.NotFound)
                : Default(path)), requests));

        var snapshot = await client.LoginAsync(Profile, "alice", "secret", token);
        Assert.False(snapshot.Capabilities.ContainsKey("sales"));
        Assert.True(snapshot.Capabilities["inventory-balances"].CanRead);
        Assert.Equal(7, await Read(client, token));
    }

    [Theory]
    [InlineData(false, ApiFailure.Network)]
    [InlineData(true, ApiFailure.Timeout)]
    public async Task TransportErrorsAndTimeoutAreDistinct(bool waitForDeadline, ApiFailure expected)
    {
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new FailureTransport(waitForDeadline), TimeSpan.FromMilliseconds(250));
        await client.LoginAsync(Profile, "alice", "secret", token);
        var error = await Assert.ThrowsAsync<ClientApiException>(() => Read(client, token));

        Assert.Equal(expected, error.Failure);
        Assert.NotNull(client.Current);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "NotFound")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Operation.Unavailable")]
    public async Task DisabledOperationContextIsUnverifiedWithoutProtocolFallback(HttpStatusCode status, string code)
    {
        const string context = "/api/v2/operations/context";
        var requests = new ConcurrentQueue<ObservedRequest>();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(path == context
            ? Json(JsonSerializer.Serialize(new { error = new { code, message = "Unavailable", details = Array.Empty<string>() } }), status)
            : Default(path)), requests));

        await client.LoginAsync(Profile, "alice", "secret", token);
        var assessment = await client.AssessAsync(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Update", token);
        Assert.Equal(WriteCapabilityAssessment.UnverifiedContext, assessment);
        var request = Assert.Single(requests, x => x.Path == context);
        Assert.Equal("GET", request.Method);
    }

    [Fact]
    public async Task ForbiddenOperationContextCannotBeReportedAsUnavailable()
    {
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script((_, path) => Task.FromResult(
            path == "/api/v2/operations/context"
                ? Json("""{"error":{"code":"Operation.Unavailable","message":"Forbidden","details":[]}}""", HttpStatusCode.Forbidden)
                : Default(path)), new()));

        await client.LoginAsync(Profile, "alice", "secret", token);
        var error = await Assert.ThrowsAsync<ClientApiException>(() =>
            client.AssessAsync(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Update", token));
        Assert.Equal(ApiFailure.Forbidden, error.Failure);
    }

    [Fact]
    public async Task AnOldRejectedLoginReportsCancellationAfterLogout()
    {
        var entered = NewSignal();
        var finish = NewSignal();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(_ => new Script(async (_, path) =>
        {
            if (path != Auth + "login")
                return Default(path);
            entered.SetResult();
            await finish.Task.WaitAsync(TestTimeout, token);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }, new()));

        var login = client.LoginAsync(Profile, "alice", "secret", token);
        await entered.Task.WaitAsync(TestTimeout, token);
        var logout = client.LogoutAsync(token);
        finish.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await login);
        await logout.WaitAsync(TestTimeout, token);
        Assert.Null(client.LastFault);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShutdownFencesInFlightCookieIssuanceAndWaitsForRevocation(bool refresh)
    {
        var issued = NewSignal();
        var finishIssuance = NewSignal();
        var revoking = NewSignal();
        var finishRevoke = NewSignal();
        var token = TestContext.Current.CancellationToken;
        using var client = new SessionClient(jar => new Script(async (request, path) =>
        {
            if (path == Auth + (refresh ? "refresh" : "login"))
            {
                issued.SetResult();
                await finishIssuance.Task.WaitAsync(TestTimeout, token);
                jar.Add(request.RequestUri!, new Cookie(RefreshCookie, "late-cookie", "/") { Secure = true });
            }

            if (path == "/read")
                return new(HttpStatusCode.Unauthorized);
            if (path == Auth + "logout")
            {
                Assert.Equal("late-cookie", jar.GetCookies(request.RequestUri!)[RefreshCookie]?.Value);
                revoking.SetResult();
                await finishRevoke.Task.WaitAsync(TestTimeout, token);
            }
            return Default(path);
        }, new()));

        Task inFlight = refresh ? await StartRefreshAsync() : client.LoginAsync(Profile, "alice", "secret", token);
        await issued.Task.WaitAsync(TestTimeout, token);
        var shutdown = client.ShutdownAsync();

        Assert.Null(client.Current);
        Assert.False(shutdown.IsCompleted);
        Assert.False(revoking.Task.IsCompleted);
        Assert.Same(shutdown, client.ShutdownAsync());
        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.LoginAsync(Profile, "new", "secret", token));
        finishIssuance.SetResult();
        await revoking.Task.WaitAsync(TestTimeout, token);
        Assert.False(shutdown.IsCompleted);
        finishRevoke.SetResult();

        Assert.Equal(SessionShutdownResult.Acknowledged, await shutdown.WaitAsync(TestTimeout, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inFlight);

        async Task<Task> StartRefreshAsync()
        {
            await client.LoginAsync(Profile, "alice", "secret", token);
            return Read(client, token);
        }
    }

    [Theory]
    [InlineData(false, SessionShutdownResult.Acknowledged)]
    [InlineData(true, SessionShutdownResult.Unconfirmed)]
    public async Task ShutdownWaitsForRetirementStartedByAccountSwitch(bool oldLogoutFails, SessionShutdownResult expected)
    {
        var oldLogout = NewSignal();
        var finishOld = NewSignal();
        var currentLogout = NewSignal();
        var token = TestContext.Current.CancellationToken;
        int scopes = 0;
        using var client = new SessionClient(_ =>
        {
            var scopeNumber = ++scopes;
            return new Script(async (_, path) =>
            {
                if (path == Auth + "logout")
                {
                    if (scopeNumber == 1)
                    {
                        oldLogout.SetResult();
                        await finishOld.Task.WaitAsync(TestTimeout, token);
                        if (oldLogoutFails)
                            return Json("""{"error":{"code":"Operation.Unavailable","message":"Unavailable","details":[]}}""",
                                HttpStatusCode.ServiceUnavailable);
                    }
                    else
                    {
                        currentLogout.SetResult();
                    }
                }
                return Default(path);
            }, new());
        });

        await client.LoginAsync(Profile, "alice", "secret", token);
        await client.LoginAsync(Profile, "alias", "secret", token);
        await oldLogout.Task.WaitAsync(TestTimeout, token);
        var shutdown = client.ShutdownAsync();
        await currentLogout.Task.WaitAsync(TestTimeout, token);

        Assert.False(shutdown.IsCompleted);
        finishOld.SetResult();
        Assert.Equal(expected, await shutdown.WaitAsync(TestTimeout, token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShutdownKeepsLogoutFailureThatFinishedEarlier(bool signInAgain)
    {
        var token = TestContext.Current.CancellationToken;
        var requests = new ConcurrentQueue<ObservedRequest>();
        int scopes = 0;
        using var client = new SessionClient(_ =>
        {
            int scopeNumber = ++scopes;
            return new Script((_, path) => Task.FromResult(scopeNumber == 1 && path == Auth + "logout"
                ? Json("""{"error":{"code":"Operation.Unavailable","message":"Unavailable","details":[]}}""",
                    HttpStatusCode.ServiceUnavailable)
                : Default(path)), requests);
        });

        await client.LoginAsync(Profile, "alice", "secret", token);
        var error = await Assert.ThrowsAsync<ClientApiException>(() => client.LogoutAsync(token));
        Assert.Equal((int)HttpStatusCode.ServiceUnavailable, error.HttpStatus);
        if (signInAgain)
            await client.LoginAsync(Profile, "alias", "secret", token);

        Assert.Equal(SessionShutdownResult.Unconfirmed, await client.ShutdownAsync().WaitAsync(TestTimeout, token));
        Assert.Equal(signInAgain ? 2 : 1, requests.Count(request => request.Path == Auth + "logout"));
    }

    [Theory]
    [InlineData(false, SessionShutdownResult.Unconfirmed)]
    [InlineData(true, SessionShutdownResult.TimedOut)]
    public async Task ShutdownDistinguishesUnconfirmedRevocationAndDeadline(bool block, SessionShutdownResult expected)
    {
        var token = TestContext.Current.CancellationToken;
        var release = NewSignal();
        using var client = new SessionClient(_ => new Script(async (_, path) =>
        {
            if (path != Auth + "logout")
                return Default(path);
            if (block)
                await release.Task.WaitAsync(TestTimeout, token);
            return new(HttpStatusCode.ServiceUnavailable);
        }, new()), shutdownTimeout: TimeSpan.FromMilliseconds(250));
        await client.LoginAsync(Profile, "alice", "secret", token);
        try
        {
            Assert.Equal(expected, await client.ShutdownAsync().WaitAsync(TestTimeout, token));
            Assert.Null(client.Current);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private sealed class FailureTransport(bool waitForDeadline) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath != "/read")
                return Default(request.RequestUri.PathAndQuery);
            if (waitForDeadline)
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new HttpRequestException("Synthetic link failure.");
        }
    }

    internal static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Task<int> Read(SessionClient client, CancellationToken token) =>
        client.GetAsync("/read", element => element.GetInt32(), token);

    internal static HttpResponseMessage Default(string path) => path switch
    {
        Auth + "login" or Auth + "refresh" => Token("token-a"),
        Auth + "me" => Identity(1, "alice"),
        Auth + "logout" => Ok("{}"),
        _ when path.StartsWith(Auth + "capabilities", StringComparison.Ordinal) => Ok("""{"read":true}"""),
        _ => Ok("7")
    };

    private static HttpResponseMessage Token(string token, int id = 1, string username = "alice") =>
        Ok($$"""{"accessToken":"{{token}}","expiresAtUtc":"2030-01-01T00:00:00Z","user":{{User(id, username)}}}""");

    private static HttpResponseMessage Identity(int id, string username) => Ok(User(id, username));
    private static string User(int id, string username) =>
        $$"""{"userId":{{id}},"username":"{{username}}","displayName":"Synthetic user"}""";

    internal static HttpResponseMessage Ok(string data) => Json($$"""{"data":{{data}}}""");
    internal static HttpResponseMessage Json(string payload, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };

    internal sealed record ObservedRequest(string Method, string Path, string? Bearer, string? Origin,
        string? RequestedWith, string? Body);

    internal sealed class Script(Func<HttpRequestMessage, string, Task<HttpResponseMessage>> send,
        ConcurrentQueue<ObservedRequest> requests) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;
            requests.Enqueue(new(request.Method.Method, path, request.Headers.Authorization?.Parameter,
                Header(request, "Origin"), Header(request, "X-Requested-With"),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return await send(request, path);
        }

        private static string? Header(HttpRequestMessage request, string name) =>
            request.Headers.TryGetValues(name, out var values) ? values.Single() : null;
    }
}
