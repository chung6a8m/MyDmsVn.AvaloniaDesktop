using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using static MyDmsVn.Client.Api.Serialization.StrictJson;

namespace MyDmsVn.Client.Api.Session;

public sealed partial class SessionClient : ICatalogWriteApi
{
    private const string PermissionCheckPath = "/api/v1/security/permissions/check?key=";

    async Task<CatalogWriteContext> ICatalogWriteApi.ReadWriteContextAsync(SessionSnapshot session,
        CatalogKind kind, CancellationToken cancellationToken)
    {
        var (operation, canRead, canWrite) = await ReadCatalogContextAsync(session, CatalogPermission(kind), cancellationToken)
            .ConfigureAwait(false);
        return new CatalogWriteContext(operation, canRead, canWrite);
    }

    async Task<CatalogWriteBaseline> ICatalogWriteApi.ReadWriteBaselineAsync(SessionSnapshot session,
        CatalogKind kind, int? id, CancellationToken cancellationToken)
    {
        var (authorized, current) = await ReadCatalogBaselineAsync(session, CatalogPermission(kind),
            CatalogOperations.PathSegment(kind), id, Decode, static row => row.Id, cancellationToken).ConfigureAwait(false);
        return new CatalogWriteBaseline(authorized, current);

        IManagedCatalogRow Decode(JsonElement data) => kind switch
        {
            CatalogKind.Customers => ReadPayload.Customer(data),
            CatalogKind.Warehouses => ReadPayload.Warehouse(data),
            CatalogKind.Employees => ReadPayload.Employee(data),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    WriteIntent ICatalogWriteApi.PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, CatalogEdit edit) => edit switch
    {
        CustomerEdit customer => Catalog.Customers.CustomerWriteCodec.Prepare(session, deploymentEpoch, customer),
        WarehouseEdit warehouse => Catalog.Warehouses.WarehouseWriteCodec.Prepare(session, deploymentEpoch, warehouse),
        EmployeeEdit employee => Catalog.Employees.EmployeeWriteCodec.Prepare(session, deploymentEpoch, employee),
        _ => throw new ArgumentOutOfRangeException(nameof(edit))
    };

    private static string CatalogPermission(CatalogKind kind) => kind switch
    {
        CatalogKind.Customers => "Catalog.Customers",
        CatalogKind.Warehouses => "Catalog.Warehouses",
        CatalogKind.Employees => "Catalog.Employees",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private Task<(OperationCapabilityContext? Operation, bool CanRead, bool CanWrite)> ReadCatalogContextAsync(
        SessionSnapshot session, string permission, CancellationToken cancellationToken) =>
        ReadForCatalogAsync(session, async (scope, lease, token) =>
        {
            var (canRead, canWrite) = await ReadCatalogGrantsAsync(scope, lease, permission, token).ConfigureAwait(false);
            OperationCapabilityContext? operation;
            try
            {
                operation = await SendAsync(scope, HttpMethod.Get, "/api/v2/operations/context", OperationContextCodec.Master,
                    token, lease.Token, header: new(MasterHeader, MasterProtocol)).ConfigureAwait(false);
            }
            catch (ClientApiException error) when (error is { HttpStatus: 503, Code: "Operation.Unavailable" }
                or { HttpStatus: 404, Code: "NotFound" })
            {
                operation = null;
            }
            return (operation, canRead, canWrite);
        }, cancellationToken);

    private Task<(bool Authorized, T? Current)> ReadCatalogBaselineAsync<T>(SessionSnapshot session, string permission,
        string family, int? id, Func<JsonElement, T> decode, Func<T, int> identity, CancellationToken cancellationToken)
        where T : class =>
        ReadForCatalogAsync<(bool, T?)>(session, async (scope, lease, token) =>
        {
            var (canRead, canWrite) = await ReadCatalogGrantsAsync(scope, lease, permission, token).ConfigureAwait(false);
            if (!canRead || !canWrite)
                return (false, null);
            if (id is null)
                return (true, null);
            var current = await SendAsync(scope, HttpMethod.Get, ReadRoutes.CatalogDetail(family, id.Value), data =>
            {
                var observed = decode(data);
                if (identity(observed) != id.Value)
                    throw new JsonException("Catalog detail does not match the requested identity.");
                return observed;
            }, token, lease.Token).ConfigureAwait(false);
            return (true, current);
        }, cancellationToken);

    private async Task<(bool CanRead, bool CanWrite)> ReadCatalogGrantsAsync(SessionScope scope, Lease lease,
        string permission, CancellationToken token)
    {
        bool canRead = await CheckAsync(permission + ".Read").ConfigureAwait(false);
        bool canWrite = await CheckAsync(permission + ".Write").ConfigureAwait(false);
        return (canRead, canWrite);

        Task<bool> CheckAsync(string key) =>
            SendAsync(scope, HttpMethod.Get, PermissionCheckPath + key, data =>
            {
                Object(data, "permissionKey", "isAllowed");
                if (String(data, "permissionKey") != key)
                    throw new JsonException("Catalog permission response does not match the requested key.");
                return Boolean(data, "isAllowed");
            }, token, lease.Token);
    }

    private async Task<T> ReadForCatalogAsync<T>(SessionSnapshot session,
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
