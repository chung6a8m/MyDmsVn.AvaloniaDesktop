using System.Collections.ObjectModel;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : ISessionClient, IDisposable
{
    private const string Auth = "/api/v1/auth/";
    private static readonly string[] Features = ["sales", "goods-receipts", "inventory-balances", "inventory-stock-card"];
    private readonly object _gate = new();
    private readonly Func<CookieContainer, HttpMessageHandler> _createHandler;
    private readonly TimeSpan _requestTimeout;
    private SessionScope? _active;
    private SessionFault? _lastFault;
    private long _generation;
    private bool _disposed;

    public SessionClient() : this(cookies => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = true,
        CookieContainer = cookies
    })
    {
    }

    internal SessionClient(Func<CookieContainer, HttpMessageHandler> createHandler, TimeSpan? requestTimeout = null)
    {
        _createHandler = createHandler;
        _requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(20);
    }

    public event Action? Changed;

    public SessionSnapshot? Current
    {
        get { lock (_gate) return _active?.Lease?.Snapshot; }
    }

    public SessionFault? LastFault
    {
        get { lock (_gate) return _lastFault; }
    }

    public async Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();

        SessionScope scope;
        SessionScope? previous;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            previous = _active;
            scope = new(profile, ++_generation, new HttpClient(_createHandler(new CookieContainer()))
            {
                Timeout = Timeout.InfiniteTimeSpan,
                MaxResponseContentBufferSize = 16 * 1024 * 1024
            }, _requestTimeout);
            _active = scope;
            _lastFault = null;
            if (previous is not null)
                previous.Lease = null;
        }

        if (previous is not null)
            _ = RetireAsync(previous, reportFailure: false);
        Changed?.Invoke();

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        try
        {
            var authenticated = await PostAuthAsync(scope, "login",
                JsonContent.Create(new { username, password }), AuthCodec.Authentication, linked.Token)
                .ConfigureAwait(false);
            var lease = await LoadLeaseAsync(scope, authenticated, linked.Token).ConfigureAwait(false);
            Publish(scope, lease, linked.Token);
            EnsureCurrent(scope, linked.Token);
            return lease.Snapshot;
        }
        catch
        {
            try
            {
                EnsureCurrent(scope, linked.Token);
            }
            finally
            {
                Invalidate(scope);
            }
            throw;
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        SessionScope? scope = Detach();
        if (scope is null)
            return;
        var logout = RetireAsync(scope, reportFailure: true);
        Changed?.Invoke();
        await logout.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task<T> GetAsync<T>(string path, Func<JsonElement, T> decode,
        CancellationToken cancellationToken, KeyValuePair<string, string>? header = null,
        SessionSnapshot? expectedSnapshot = null)
    {
        SessionScope scope;
        Lease lease;
        lock (_gate)
        {
            scope = _active ?? throw new ClientApiException(ApiFailure.NoSession);
            lease = scope.Lease ?? throw new ClientApiException(ApiFailure.NoSession);
            if (expectedSnapshot is not null && !ReferenceEquals(lease.Snapshot, expectedSnapshot))
                throw new OperationCanceledException("The session policy has changed.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        try
        {
            return await SendReadAsync(lease).ConfigureAwait(false);
        }
        catch (ClientApiException error) when (error.Failure == ApiFailure.Unauthorized && expectedSnapshot is null)
        {
            lease = await RefreshAsync(scope, lease).WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await SendReadAsync(lease).ConfigureAwait(false);
            }
            catch (ClientApiException retryError) when (retryError.Failure == ApiFailure.Unauthorized)
            {
                Invalidate(scope, lease, retryError.Failure);
                throw;
            }
        }

        async Task<T> SendReadAsync(Lease authorized)
        {
            try
            {
                return await SendAsync(scope, HttpMethod.Get, path, decode, linked.Token, authorized.Token,
                    header: header).ConfigureAwait(false);
            }
            finally
            {
                EnsureCurrent(scope, linked.Token);
            }
        }
    }

    private Task<Lease> RefreshAsync(SessionScope scope, Lease rejected)
    {
        TaskCompletionSource<Lease> pending;
        lock (_gate)
        {
            EnsureCurrent(scope, scope.Stale);
            if (scope.Lease != rejected)
                return Task.FromResult(scope.Lease!);
            if (scope.Refresh is not null)
                return scope.Refresh.Task;
            pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            scope.Refresh = pending;
        }

        _ = CompleteRefreshAsync(scope, rejected, pending);
        return pending.Task;
    }

    private async Task CompleteRefreshAsync(SessionScope scope, Lease previous, TaskCompletionSource<Lease> pending)
    {
        try
        {
            var authenticated = await PostAuthAsync(scope, "refresh", null, AuthCodec.Authentication,
                scope.Stale).ConfigureAwait(false);
            if (authenticated.Identity.UserId != previous.Snapshot.Identity.UserId)
                throw new ClientApiException(ApiFailure.InvalidResponse);

            var lease = await LoadLeaseAsync(scope, authenticated, scope.Stale).ConfigureAwait(false);
            Publish(scope, lease, scope.Stale);
            pending.TrySetResult(lease);
        }
        catch (Exception error)
        {
            if (Detach(scope, failure: (error as ClientApiException)?.Failure) is not null)
            {
                pending.TrySetException(error);
                _ = pending.Task.Exception; // A canceled waiter can leave the shared operation unobserved.
                _ = RetireAsync(scope, reportFailure: false);
                Changed?.Invoke();
            }
            else
            {
                pending.TrySetCanceled();
            }
        }
        finally
        {
            lock (_gate)
                scope.Refresh = null;
        }
    }

    private async Task<Lease> LoadLeaseAsync(SessionScope scope, AuthenticatedSession authenticated,
        CancellationToken cancellationToken)
    {
        var identity = await SendAsync(scope, HttpMethod.Get, Auth + "me", AuthCodec.Identity,
            cancellationToken, authenticated.AccessToken).ConfigureAwait(false);
        if (identity.UserId != authenticated.Identity.UserId)
            throw new ClientApiException(ApiFailure.InvalidResponse);

        var capabilities = new Dictionary<string, SessionCapabilities>(StringComparer.Ordinal);
        foreach (string feature in Features)
        {
            try
            {
                capabilities.Add(feature, await SendAsync(scope, HttpMethod.Get, Auth + "capabilities?feature=" + feature,
                    AuthCodec.Capabilities, cancellationToken, authenticated.AccessToken).ConfigureAwait(false));
            }
            catch (ClientApiException error) when (error.HttpStatus is 403 or 404 or 501)
            {
                // Absence in the snapshot means the server did not grant capability evidence.
            }
        }

        return new Lease(authenticated.AccessToken,
            new(scope.Generation, scope.Profile, identity,
                new ReadOnlyDictionary<string, SessionCapabilities>(capabilities)));
    }

    private void Publish(SessionScope scope, Lease lease, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            EnsureCurrent(scope, cancellationToken);
            scope.Lease = lease;
        }

        Changed?.Invoke();
    }

    private void EnsureCurrent(SessionScope scope, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!ReferenceEquals(_active, scope))
                throw new OperationCanceledException("The session has changed.");
        }
    }

    private void Invalidate(SessionScope scope, Lease? expectedLease = null, ApiFailure? failure = null)
    {
        if (Detach(scope, expectedLease, failure) is null)
            return;
        _ = RetireAsync(scope, reportFailure: false);
        Changed?.Invoke();
    }

    private SessionScope? Detach(SessionScope? expected = null, Lease? expectedLease = null,
        ApiFailure? failure = null, bool disposing = false)
    {
        lock (_gate)
        {
            if (disposing)
                _disposed = true;
            if ((expected is not null && !ReferenceEquals(_active, expected))
                || (expectedLease is not null && !ReferenceEquals(_active?.Lease, expectedLease)))
                return null;
            var scope = _active;
            _active = null;
            _lastFault = scope is not null && failure is { } reason ? new(scope.Generation, reason) : null;
            if (scope is not null)
                scope.Lease = null;
            return scope;
        }
    }

    private static async Task<T> PostAuthAsync<T>(SessionScope scope, string action, HttpContent? content,
        Func<JsonElement, T> decode, CancellationToken cancellationToken)
    {
        using (content)
        {
            await scope.CookieRequests.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Once dispatched, login/refresh may already have issued or rotated the cookie.
                // Drain the bounded response so retirement can revoke that cookie on the same jar.
                var response = await SendAsync(scope, HttpMethod.Post, Auth + action, decode,
                    CancellationToken.None, content: content).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return response;
            }
            finally
            {
                scope.CookieRequests.Release();
            }
        }
    }

    private static async Task RetireAsync(SessionScope scope, bool reportFailure)
    {
        scope.Cancel();
        scope.Refresh?.TrySetCanceled(scope.Stale);
        try
        {
            await PostAuthAsync(scope, "logout", null, AuthCodec.Logout,
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (ClientApiException) when (!reportFailure)
        {
            // The local session is already closed. The server cookie may already be expired.
        }
        finally
        {
            scope.Dispose();
        }
    }

    private static async Task<T> SendAsync<T>(SessionScope scope, HttpMethod method, string path,
        Func<JsonElement, T> decode, CancellationToken cancellationToken, string? bearer = null,
        HttpContent? content = null, KeyValuePair<string, string>? header = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string authority = scope.Profile.Origin.GetLeftPart(UriPartial.Authority);
        if (!path.StartsWith('/') || !Uri.TryCreate(scope.Profile.Origin, path, out var target)
            || target.UserInfo.Length != 0 || target.Fragment.Length != 0
            || !string.Equals(target.GetLeftPart(UriPartial.Authority), authority, StringComparison.Ordinal))
            throw new ArgumentException("The request must use this session's origin.", nameof(path));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(scope.RequestTimeout);
        try
        {
            using var request = new HttpRequestMessage(method, target) { Content = content };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (bearer is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (header is { } extra)
                request.Headers.Add(extra.Key, extra.Value);
            if (method == HttpMethod.Post)
            {
                request.Headers.Add("Origin", authority);
                request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            }

            using var response = await scope.Http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw await ClassifyAsync(response, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new ClientApiException(ApiFailure.InvalidResponse);

            using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
            return decode(AuthCodec.Data(json.RootElement));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new ClientApiException(ApiFailure.Timeout);
        }
        catch (HttpRequestException error)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ClientApiException(error.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded
                ? ApiFailure.InvalidResponse : ApiFailure.Network);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ClientApiException(ApiFailure.InvalidResponse);
        }
    }

    private static async Task<ClientApiException> ClassifyAsync(HttpResponseMessage response, CancellationToken token)
    {
        var failure = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ApiFailure.Unauthorized,
            HttpStatusCode.Forbidden => ApiFailure.Forbidden,
            _ when (int)response.StatusCode is >= 400 and <= 599 => ApiFailure.Application,
            _ => ApiFailure.InvalidResponse
        };

        string? code = null;
        if (failure != ApiFailure.InvalidResponse)
        {
            try
            {
                using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var json = await JsonDocument.ParseAsync(body, cancellationToken: token).ConfigureAwait(false);
                code = AuthCodec.ErrorCode(json.RootElement);
            }
            catch (JsonException)
            {
                // Authentication and authorization remain identifiable by HTTP status alone.
            }
        }

        return new ClientApiException(failure, code, (int)response.StatusCode);
    }

    public void Dispose()
    {
        var scope = Detach(disposing: true);
        if (scope is not null)
            _ = RetireAsync(scope, reportFailure: false);
    }

    private sealed class Lease(string token, SessionSnapshot snapshot)
    {
        public string Token { get; } = token;
        public SessionSnapshot Snapshot { get; } = snapshot;
    }

    private sealed class SessionScope : IDisposable
    {
        private readonly CancellationTokenSource _stale = new();

        public SessionScope(ConnectionProfile profile, long generation, HttpClient http, TimeSpan requestTimeout)
        {
            Profile = profile;
            Generation = generation;
            Http = http;
            RequestTimeout = requestTimeout;
            Stale = _stale.Token;
        }

        public ConnectionProfile Profile { get; }
        public long Generation { get; }
        public HttpClient Http { get; }
        public TimeSpan RequestTimeout { get; }
        public CancellationToken Stale { get; }
        public SemaphoreSlim CookieRequests { get; } = new(1);
        public Lease? Lease { get; set; }
        public TaskCompletionSource<Lease>? Refresh { get; set; }

        public void Cancel() => _stale.Cancel();

        public void Dispose()
        {
            Http.Dispose();
            _stale.Dispose();
        }
    }
}
