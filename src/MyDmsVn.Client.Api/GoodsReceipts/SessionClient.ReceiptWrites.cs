using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.GoodsReceipts;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IReceiptWriteApi
{
    private const string ReceiptCapabilityPath = Auth + "capabilities?feature=goods-receipts";

    Task<ReceiptWriteContext> IReceiptWriteApi.ReadReceiptWriteContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadBoundOperationAsync(session, async (scope, lease, token) =>
        {
            var grants = await ReadReceiptGrantsAsync(scope, lease, token).ConfigureAwait(false);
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
            return new ReceiptWriteContext(operation, grants.CanRead, grants.CanWrite, grants.CanPost);
        }, cancellationToken);

    Task<ReceiptWriteBaseline> IReceiptWriteApi.ReadReceiptWriteBaselineAsync(SessionSnapshot session, long? receiptId,
        bool posting, CancellationToken cancellationToken) =>
        ReadBoundOperationAsync(session, async (scope, lease, token) =>
        {
            var grants = await ReadReceiptGrantsAsync(scope, lease, token).ConfigureAwait(false);
            if (!grants.CanRead || !(posting ? grants.CanPost : grants.CanWrite))
                return new ReceiptWriteBaseline(false, null);
            if (receiptId is null)
                return new ReceiptWriteBaseline(true, null);

            var receipt = await SendAsync(scope, HttpMethod.Get, ReadRoutes.Receipt(receiptId.Value), data =>
            {
                var observed = ReadPayload.Receipt(data);
                if (observed.ReceiptId != receiptId.Value)
                    throw new JsonException("Receipt detail does not match the requested identity.");
                return observed;
            }, token, lease.Token).ConfigureAwait(false);
            return new ReceiptWriteBaseline(true, receipt);
        }, cancellationToken);

    private Task<SessionCapabilities> ReadReceiptGrantsAsync(SessionScope scope, Lease lease, CancellationToken token) =>
        SendAsync(scope, HttpMethod.Get, ReceiptCapabilityPath, AuthCodec.ReceiptCapabilities, token, lease.Token);

    string IReceiptWriteApi.FingerprintReceiptWrite(ReceiptSubmission submission) =>
        ReceiptWriteCodec.Encode(submission, includeRequest: false).Fingerprint;

    WriteIntent IReceiptWriteApi.PrepareReceiptWrite(SessionSnapshot session, Guid deploymentEpoch, ReceiptSubmission submission) =>
        ReceiptWriteCodec.Prepare(session, deploymentEpoch, submission);

    string IReceiptWriteApi.FingerprintReceiptPost(long receiptId, string originalVersion) =>
        ReceiptWriteCodec.EncodePost(receiptId, originalVersion, includeRequest: false).Fingerprint;

    WriteIntent IReceiptWriteApi.PrepareReceiptPost(SessionSnapshot session, Guid deploymentEpoch, long receiptId,
        string originalVersion) =>
        ReceiptWriteCodec.PreparePost(session, deploymentEpoch, receiptId, originalVersion);
}
