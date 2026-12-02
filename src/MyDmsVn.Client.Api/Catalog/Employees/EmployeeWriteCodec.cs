using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Catalog.Employees;

internal static class EmployeeWriteCodec
{
    internal static WriteIntent Prepare(SessionSnapshot session, Guid deploymentEpoch, EmployeeEdit edit) =>
        CatalogWriteCodec.Prepare(session, deploymentEpoch, "employees", edit.Action.ToString(),
            edit.Original?.Id, edit.Original?.RowVersion, edit.IsActive,
            new { code = edit.Code, name = edit.Name, phone = edit.Phone, userId = edit.UserId },
            edit.Code, edit.Name, edit.Phone, edit.UserId);
}
