using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IWriteCapabilityProbe, IOperationAdmissionPolicy
{
    public async Task<WriteCapabilityAssessment> AssessAsync(WriteCapabilityProfile profile, string kind,
        CancellationToken cancellationToken, Guid? expectedEpoch = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (profile == WriteCapabilityProfile.ReadOnly)
            return WriteCapabilityAssessment.ReadOnly;
        if (profile is not (WriteCapabilityProfile.DocumentWeb5 or WriteCapabilityProfile.MasterWriteV1))
            return WriteCapabilityAssessment.UnsupportedProtocol;

        var snapshot = Current;
        if (snapshot is null)
            return WriteCapabilityAssessment.UnverifiedContext;

        return await AssessBoundAsync(snapshot, profile, kind, snapshot.Capabilities, false,
            cancellationToken, expectedEpoch).ConfigureAwait(false);
    }

    async Task<SessionSnapshot?> IOperationAdmissionPolicy.AdmitAsync(SessionSnapshot session, PendingOperation pending,
        bool masterFeatureWriteGranted, CancellationToken cancellationToken)
    {
        pending.Validate();
        if (!OwnsOperation(session, pending))
            return null;

        var (scope, lease) = OperationLease(session, requireExactSnapshot: false);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(scope.Stale, cancellationToken);
        try
        {
            return await AdmitWithLeaseAsync(lease).ConfigureAwait(false);
        }
        catch (ClientApiException error) when (error.Failure == ApiFailure.Unauthorized)
        {
            // Refresh and repeat only the read-only checks before the durable barrier.
            lease = await RefreshAsync(scope, lease).WaitAsync(linked.Token).ConfigureAwait(false);
            return await AdmitWithLeaseAsync(lease).ConfigureAwait(false);
        }

        async Task<SessionSnapshot?> AdmitWithLeaseAsync(Lease admitted)
        {
            var snapshot = admitted.Snapshot;
            var profile = WriteCapabilityProfile.MasterWriteV1;
            var features = snapshot.Capabilities;
            if (pending.Protocol != MasterProtocol)
            {
                profile = WriteCapabilityProfile.DocumentWeb5;
                bool receipt = pending.Kind.StartsWith("Receipt.", StringComparison.Ordinal);
                string feature = receipt ? "goods-receipts" : "sales";
                var grant = await GetAsync<SessionCapabilities>(Auth + "capabilities?feature=" + feature,
                    receipt ? AuthCodec.ReceiptCapabilities : AuthCodec.Capabilities,
                    linked.Token, expectedSnapshot: snapshot).ConfigureAwait(false);
                if ((receipt || pending.Kind == "Sales.Post") && !grant.CanRead)
                    return null;
                features = new Dictionary<string, SessionCapabilities>(StringComparer.Ordinal) { [feature] = grant };
            }

            var assessment = await AssessBoundAsync(snapshot, profile, pending.Kind, features,
                masterFeatureWriteGranted, linked.Token, pending.DeploymentEpoch,
                requireCatalogConcurrency: pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal)).ConfigureAwait(false);
            return assessment == WriteCapabilityAssessment.Supported ? snapshot : null;
        }
    }

    private async Task<WriteCapabilityAssessment> AssessBoundAsync(SessionSnapshot snapshot, WriteCapabilityProfile profile,
        string kind, IReadOnlyDictionary<string, SessionCapabilities> features, bool masterFeatureWriteGranted,
        CancellationToken cancellationToken, Guid? expectedEpoch, bool requireCatalogConcurrency = false)
    {
        const string path = "/api/v2/operations/context";
        OperationCapabilityContext? context;
        try
        {
            context = profile == WriteCapabilityProfile.MasterWriteV1
                ? await GetAsync(path, OperationContextCodec.Master, cancellationToken,
                    new KeyValuePair<string, string>(MasterHeader, MasterProtocol), snapshot).ConfigureAwait(false)
                : await GetAsync(path, OperationContextCodec.Document, cancellationToken, expectedSnapshot: snapshot).ConfigureAwait(false);
        }
        catch (ClientApiException error) when (error is { HttpStatus: 503, Code: "Operation.Unavailable" }
            or { HttpStatus: 404, Code: "NotFound" })
        {
            context = null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(snapshot, Current))
            throw new OperationCanceledException("The session changed during capability assessment.");

        // The Catalog/Security feature supplies its independently verified current permission.
        return WriteCapabilityPolicy.Evaluate(profile, kind, snapshot.Identity.UserId, context, features,
            masterFeatureWriteGranted, expectedEpoch, requireCatalogConcurrency);
    }
}
