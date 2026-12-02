using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Operations;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IOperationRecoveryApi, IOperationMutationApi
{
    private const string EpochHeader = "X-MyDmsVn-Deployment-Epoch";
    private const string FingerprintHeader = "X-MyDmsVn-Operation-Fingerprint";
    private const string MasterHeader = "X-MyDmsVn-Master-Write";
    private const string MasterProtocol = "master-write-v1";

    async Task<OperationEvidence?> IOperationRecoveryApi.ReadOutcomeAsync(SessionSnapshot session,
        PendingOperation pending, CancellationToken cancellationToken)
    {
        if (!pending.IsRecoverableProtocol || !OwnsOperation(session, pending))
            return null;
        try
        {
            pending.ValidateForRecovery();
        }
        catch (ArgumentException)
        {
            return null;
        }

        var (scope, lease) = OperationLease(session, requireExactSnapshot: false);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        try
        {
            return await ReadOutcomeWithLeaseAsync(scope, lease, pending, linked.Token).ConfigureAwait(false);
        }
        catch (ClientApiException error) when (error.Failure == ApiFailure.Unauthorized)
        {
            // Only this explicit recovery read may refresh. A mutation's HTTP 401
            // reaches the coordinator before any follow-up request is attempted.
            lease = await RefreshAsync(scope, lease).WaitAsync(linked.Token).ConfigureAwait(false);
            return await ReadOutcomeWithLeaseAsync(scope, lease, pending, linked.Token).ConfigureAwait(false);
        }
    }

    private async Task<OperationEvidence?> ReadOutcomeWithLeaseAsync(SessionScope scope, Lease lease,
        PendingOperation pending, CancellationToken cancellationToken)
    {
        try
        {
            bool legacy = pending.Protocol == "web4-v1";
            if (legacy)
            {
                // WEB4 status has no protocol or actor member. Its authenticated v1 context
                // binds those values and its protected status validates epoch and proof again.
                var context = await SendAsync(scope, HttpMethod.Get, "/api/v1/operations/context",
                    OperationContextCodec.LegacyDocument, cancellationToken, lease.Token).ConfigureAwait(false);
                if (context.Protocol != pending.Protocol || context.ActorUserId != pending.ActorUserId
                    || context.DeploymentEpoch != pending.DeploymentEpoch)
                    return null;
                EnsureOperationLease(scope, lease, cancellationToken);
            }

            var path = legacy
                ? $"/api/v1/operations/{pending.OperationId:D}"
                : $"/api/v2/operations/{pending.OperationId:D}/resolution";
            return await SendAsync(scope, HttpMethod.Get, path,
                data => OperationEvidenceCodec.Read(data, pending), cancellationToken, lease.Token,
                additionalHeaders: OperationHeaders(pending, mutation: false)).ConfigureAwait(false);
        }
        finally
        {
            EnsureOperationLease(scope, lease, cancellationToken);
        }
    }

    async Task<OperationEvidence?> IOperationMutationApi.DispatchOnceAsync(SessionSnapshot session,
        PendingOperation pending, ReadOnlyMemory<byte> requestBody, string? originalRowVersion,
        CancellationToken cancellationToken)
    {
        pending.Validate();
        if (!OwnsOperation(session, pending))
            throw new OperationCanceledException("The operation does not belong to the admitted session.");

        List<KeyValuePair<string, string>> headers = OperationHeaders(pending, mutation: true);
        if (pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal) && pending.TargetId is not null)
        {
            try
            {
                string rowVersion = ReadFields.ValidateVersion(originalRowVersion ?? "", "rowVersion");
                headers.Add(new("X-MyDmsVn-Catalog-RowVersion", rowVersion));
            }
            catch (System.Text.Json.JsonException)
            {
                throw new ClientApiException(ApiFailure.InvalidResponse);
            }
        }
        var path = pending.RouteScope;
        int start = path.IndexOf('{');
        if (pending.TargetId is { } id && start >= 0)
            path = path[..start] + id.ToString(CultureInfo.InvariantCulture) + path[(path.IndexOf('}', start) + 1)..];

        var (scope, lease) = OperationLease(session);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        byte[] body = requestBody.ToArray();
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        try
        {
            // Mutation success envelopes contain the business result, without the complete durable
            // operation identity. Only the protected resolution read can produce terminal evidence.
            await SendAsync(scope, new HttpMethod(pending.Method), path, _ => true,
                linked.Token, lease.Token, content, additionalHeaders: headers,
                singleAttempt: true).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
            EnsureOperationLease(scope, lease, linked.Token);
        }

        try
        {
            return await ReadOutcomeWithLeaseAsync(scope, lease, pending, linked.Token).ConfigureAwait(false);
        }
        catch (ClientApiException)
        {
            // A resolution read error is not an error about the submitted editor snapshot.
            return null;
        }
    }

    private async Task<T> ReadBoundOperationAsync<T>(SessionSnapshot session,
        Func<SessionScope, Lease, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        var (scope, lease) = OperationLease(session, requireExactSnapshot: false);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        try
        {
            try
            {
                return await read(scope, lease, linked.Token).ConfigureAwait(false);
            }
            catch (ClientApiException error) when (error.Failure == ApiFailure.Unauthorized)
            {
                lease = await RefreshAsync(scope, lease).WaitAsync(linked.Token).ConfigureAwait(false);
                return await read(scope, lease, linked.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            EnsureOperationLease(scope, lease, linked.Token);
        }
    }

    private static bool OwnsOperation(SessionSnapshot session, PendingOperation pending) =>
        session.Identity.UserId == pending.ActorUserId
        && session.Profile.Origin.GetLeftPart(UriPartial.Authority) == pending.Origin;

    private (SessionScope Scope, Lease Lease) OperationLease(SessionSnapshot expected, bool requireExactSnapshot = true)
    {
        lock (_gate)
        {
            var scope = _active ?? throw new ClientApiException(ApiFailure.NoSession);
            var lease = scope.Lease ?? throw new ClientApiException(ApiFailure.NoSession);
            var actual = lease.Snapshot;
            if (!ReferenceEquals(actual, expected) && (requireExactSnapshot
                || actual.Generation != expected.Generation || actual.Identity.UserId != expected.Identity.UserId
                || actual.Profile != expected.Profile))
                throw new OperationCanceledException("The session policy has changed.");
            return (scope, lease);
        }
    }

    private void EnsureOperationLease(SessionScope scope, Lease lease, CancellationToken token)
    {
        lock (_gate)
        {
            EnsureCurrent(scope, token);
            if (!ReferenceEquals(scope.Lease, lease))
                throw new OperationCanceledException("The session policy has changed.");
        }
    }

    private static List<KeyValuePair<string, string>> OperationHeaders(PendingOperation pending, bool mutation)
    {
        List<KeyValuePair<string, string>> headers = [new(EpochHeader, pending.DeploymentEpoch.ToString("D"))];
        if (mutation)
            headers.Add(new("Idempotency-Key", pending.OperationId.ToString("D")));
        if (!mutation || pending.Protocol == MasterProtocol)
            headers.Add(new(FingerprintHeader, pending.Fingerprint));
        if (pending.Protocol == MasterProtocol)
            headers.Add(new(MasterHeader, MasterProtocol));
        return headers;
    }
}
