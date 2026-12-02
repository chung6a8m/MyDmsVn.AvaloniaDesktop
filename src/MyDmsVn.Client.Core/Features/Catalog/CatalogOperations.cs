using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.Catalog;

public static class CatalogOperations
{
    public static string PathSegment(CatalogKind kind) => kind switch
    {
        CatalogKind.Customers => "customers",
        CatalogKind.Warehouses => "warehouses",
        CatalogKind.Employees => "employees",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string Kind(CatalogKind kind, CatalogWriteAction action) => Enum.IsDefined(action)
        ? $"Catalog.{PathSegment(kind)}.{action}"
        : throw new ArgumentOutOfRangeException(nameof(action));

    internal static string EntityName(CatalogKind kind) => kind switch
    {
        CatalogKind.Customers => "Customer",
        CatalogKind.Warehouses => "Warehouse",
        CatalogKind.Employees => "Employee",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static bool IsManagedOperation(PendingOperation pending) =>
        Includes(CatalogKind.Customers, pending) || Includes(CatalogKind.Warehouses, pending) || Includes(CatalogKind.Employees, pending);

    internal static bool Includes(CatalogKind kind, PendingOperation pending) =>
        pending.Protocol == "master-write-v1" &&
        (pending.Kind == Kind(kind, CatalogWriteAction.Create) ||
         pending.Kind == Kind(kind, CatalogWriteAction.Update) ||
         pending.Kind == Kind(kind, CatalogWriteAction.SetActive));
}
