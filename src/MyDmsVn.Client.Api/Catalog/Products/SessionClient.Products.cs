using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using static MyDmsVn.Client.Api.Serialization.StrictJson;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IProductWriteApi
{
    private const string ProductReadPermission = "Catalog.Products.Read";
    private const string ProductWritePermission = "Catalog.Products.Write";
    private const string PermissionCheckPath = "/api/v1/security/permissions/check?key=";

    Task<ProductWriteContext> IProductWriteApi.ReadProductWriteContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken) =>
        ReadForProductAsync(session, async (scope, lease, token) =>
        {
            var (canRead, canWrite) = await ReadProductGrantsAsync(scope, lease, token).ConfigureAwait(false);
            OperationCapabilityContext? context;
            try
            {
                context = await SendAsync(scope, HttpMethod.Get, "/api/v2/operations/context", OperationContextCodec.Master,
                    token, lease.Token, header: new(MasterHeader, MasterProtocol)).ConfigureAwait(false);
            }
            catch (ClientApiException error) when (error is { HttpStatus: 503, Code: "Operation.Unavailable" }
                or { HttpStatus: 404, Code: "NotFound" })
            {
                context = null;
            }
            return new ProductWriteContext(context, canRead, canWrite);
        }, cancellationToken);

    Task<ProductWriteBaseline> IProductWriteApi.ReadProductWriteBaselineAsync(SessionSnapshot session, int? productId,
        CancellationToken cancellationToken) =>
        ReadForProductAsync(session, async (scope, lease, token) =>
        {
            var (canRead, canWrite) = await ReadProductGrantsAsync(scope, lease, token).ConfigureAwait(false);
            if (!canRead || !canWrite)
                return new ProductWriteBaseline(false, null);
            if (productId is null)
                return new ProductWriteBaseline(true, null);
            var product = await SendAsync(scope, HttpMethod.Get, ReadRoutes.CatalogDetail("products", productId.Value), data =>
            {
                var observed = ReadPayload.Product(data);
                if (observed.Id != productId.Value)
                    throw new JsonException("Product detail does not match the requested identity.");
                return observed;
            }, token, lease.Token).ConfigureAwait(false);
            return new ProductWriteBaseline(true, product);
        }, cancellationToken);

    WriteIntent IProductWriteApi.PrepareProductWrite(SessionSnapshot session, Guid deploymentEpoch, ProductEdit edit) =>
        Catalog.Products.ProductWriteCodec.Prepare(session, deploymentEpoch, edit);

    private async Task<(bool CanRead, bool CanWrite)> ReadProductGrantsAsync(SessionScope scope, Lease lease, CancellationToken token)
    {
        bool canRead = await CheckAsync(ProductReadPermission).ConfigureAwait(false);
        bool canWrite = await CheckAsync(ProductWritePermission).ConfigureAwait(false);
        return (canRead, canWrite);

        Task<bool> CheckAsync(string key) =>
            SendAsync(scope, HttpMethod.Get, PermissionCheckPath + key, data =>
            {
                Object(data, "permissionKey", "isAllowed");
                if (String(data, "permissionKey") != key)
                    throw new JsonException("Product permission response does not match the requested key.");
                return Boolean(data, "isAllowed");
            }, token, lease.Token);
    }

    private async Task<T> ReadForProductAsync<T>(SessionSnapshot session,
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
}
