using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog.Warehouses;

internal static class WarehouseWriteCodec
{
    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, WarehouseEdit edit) =>
        CatalogWriteCodec.Prepare(session, deploymentEpoch, "warehouses", edit.Action.ToString(),
            edit.Original?.Id, edit.Original?.RowVersion, edit.IsActive,
            new { code = edit.Code, name = edit.Name, address = edit.Address },
            edit.Code, edit.Name, edit.Address);
}
