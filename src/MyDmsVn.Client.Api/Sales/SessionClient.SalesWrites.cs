using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : ISalesWriteApi, ISalesPostApi
{
    private const string SalesCapabilityPath = Auth + "capabilities?feature=sales";

    Task<SalesWriteContext> ISalesWriteApi.ReadSalesWriteContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadSalesWriteContextAsync(session, cancellationToken);

    Task<SalesWriteContext> ISalesPostApi.ReadSalesPostContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadSalesWriteContextAsync(session, cancellationToken);

    private Task<SalesWriteContext> ReadSalesWriteContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadBoundOperationAsync(session, async (scope, lease, token) =>
        {
            var grants = await ReadSalesGrantsAsync(scope, lease, token).ConfigureAwait(false);
            OperationCapabilityContext? operation;
            try
            {
                operation = await SendAsync(scope, HttpMethod.Get, "/api/v2/operations/context",
                    OperationContextCodec.Document, token, lease.Token).ConfigureAwait(false);
            }
            catch (ClientApiException error) when (error is { HttpStatus: 503, Code: "Operation.Unavailable" }
                or { HttpStatus: 404, Code: "NotFound" })
            {
                operation = null;
            }
            return new SalesWriteContext(operation, grants.CanRead, grants.CanWrite, grants.CanPost);
        }, cancellationToken);

    Task<SalesWriteBaseline> ISalesWriteApi.ReadSalesWriteBaselineAsync(SessionSnapshot session, long? saleId,
        CancellationToken cancellationToken) =>
        ReadSalesBaselineAsync(session, saleId, posting: false, cancellationToken);

    Task<SalesWriteBaseline> ISalesPostApi.ReadSalesPostBaselineAsync(SessionSnapshot session, long saleId,
        CancellationToken cancellationToken) =>
        ReadSalesBaselineAsync(session, saleId, posting: true, cancellationToken);

    private Task<SalesWriteBaseline> ReadSalesBaselineAsync(SessionSnapshot session, long? saleId, bool posting,
        CancellationToken cancellationToken) =>
        ReadBoundOperationAsync(session, async (scope, lease, token) =>
        {
            var grants = await ReadSalesGrantsAsync(scope, lease, token).ConfigureAwait(false);
            if (!grants.CanRead || !(posting ? grants.CanPost : grants.CanWrite))
                return new SalesWriteBaseline(false, null);
            if (saleId is null)
                return new SalesWriteBaseline(true, null);

            var sale = await SendAsync(scope, HttpMethod.Get, ReadRoutes.Sale(saleId.Value), data =>
            {
                var observed = ReadPayload.Sale(data);
                if (observed.SaleId != saleId.Value)
                    throw new JsonException("Sales detail does not match the requested identity.");
                return observed;
            }, token, lease.Token).ConfigureAwait(false);
            return new SalesWriteBaseline(true, sale);
        }, cancellationToken);

    private Task<SessionCapabilities> ReadSalesGrantsAsync(SessionScope scope, Lease lease, CancellationToken token) =>
        SendAsync(scope, HttpMethod.Get, SalesCapabilityPath, AuthCodec.Capabilities, token, lease.Token);

    string ISalesWriteApi.FingerprintSalesWrite(SalesSubmission submission) =>
        Sales.SalesWriteCodec.Fingerprint(submission);

    WriteIntent ISalesWriteApi.PrepareSalesWrite(SessionSnapshot session, Guid deploymentEpoch, SalesSubmission submission) =>
        Sales.SalesWriteCodec.Prepare(session, deploymentEpoch, submission);

    string ISalesPostApi.FingerprintSalesPost(long saleId, string originalVersion) =>
        Sales.SalesWriteCodec.FingerprintPost(saleId, originalVersion);

    WriteIntent ISalesPostApi.PrepareSalesPost(SessionSnapshot session, Guid deploymentEpoch, long saleId,
        string originalVersion) =>
        Sales.SalesWriteCodec.PreparePost(session, deploymentEpoch, saleId, originalVersion);
}
