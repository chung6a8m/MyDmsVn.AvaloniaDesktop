using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog.Products;

internal static class ProductWriteCodec
{
    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, ProductEdit edit) =>
        CatalogWriteCodec.Prepare(session, deploymentEpoch, "products", edit.Action.ToString(),
            edit.Original?.Id, edit.Original?.RowVersion, edit.IsActive,
            new { code = edit.Code, name = edit.Name, unit = edit.Unit },
            edit.Code, edit.Name, edit.Unit);
}
