using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog.Customers;

internal static class CustomerWriteCodec
{
    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, CustomerEdit edit) =>
        CatalogWriteCodec.Prepare(session, deploymentEpoch, "customers", edit.Action.ToString(),
            edit.Original?.Id, edit.Original?.RowVersion, edit.IsActive,
            new { code = edit.Code, name = edit.Name, address = edit.Address, phone = edit.Phone, taxCode = edit.TaxCode },
            edit.Code, edit.Name, edit.Address, edit.Phone, edit.TaxCode);
}
