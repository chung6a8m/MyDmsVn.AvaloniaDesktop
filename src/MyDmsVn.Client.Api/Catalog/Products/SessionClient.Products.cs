using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : IProductWriteApi
{
    private const string ProductPermission = "Catalog.Products";

    async Task<ProductWriteContext> IProductWriteApi.ReadProductWriteContextAsync(SessionSnapshot session,
        CancellationToken cancellationToken)
    {
        var (operation, canRead, canWrite) = await ReadCatalogContextAsync(session, ProductPermission, cancellationToken)
            .ConfigureAwait(false);
        return new ProductWriteContext(operation, canRead, canWrite);
    }

    async Task<ProductWriteBaseline> IProductWriteApi.ReadProductWriteBaselineAsync(SessionSnapshot session,
        int? productId, CancellationToken cancellationToken)
    {
        var (authorized, current) = await ReadCatalogBaselineAsync(session, ProductPermission, "products",
            productId, ReadPayload.Product, static product => product.Id, cancellationToken).ConfigureAwait(false);
        return new ProductWriteBaseline(authorized, current);
    }

    WriteIntent IProductWriteApi.PrepareProductWrite(SessionSnapshot session, Guid deploymentEpoch, ProductEdit edit) =>
        Catalog.Products.ProductWriteCodec.Prepare(session, deploymentEpoch, edit);
}
