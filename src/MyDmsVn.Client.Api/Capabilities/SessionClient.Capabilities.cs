using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IWriteCapabilityProbe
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

        const string path = "/api/v2/operations/context";
        OperationCapabilityContext? context;
        try
        {
            context = profile == WriteCapabilityProfile.MasterWriteV1
                ? await GetAsync(path, OperationContextCodec.Master, cancellationToken,
                    new KeyValuePair<string, string>("X-MyDmsVn-Master-Write", "master-write-v1"), snapshot).ConfigureAwait(false)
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

        // Auth capabilities cover Sales/Receipt only. Master feature write permissions are
        // assessed by the future Catalog/Security use cases, independently of the context.
        return WriteCapabilityPolicy.Evaluate(profile, kind, snapshot.Identity.UserId, context, snapshot.Capabilities,
            expectedEpoch: expectedEpoch);
    }
}
