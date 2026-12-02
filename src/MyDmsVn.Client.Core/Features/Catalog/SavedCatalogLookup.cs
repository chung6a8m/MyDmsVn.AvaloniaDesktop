using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Features.Catalog;

public enum SavedCatalogStatus { Active, Inactive, Missing, Unavailable }

public sealed record SavedCatalogReference(CatalogKind Kind, int Id, SavedCatalogStatus Status,
    string? Code = null, string? Name = null);

public sealed class SavedCatalogLookup(ISessionClient sessionClient, IManagedCatalogDetailReader reader)
{
    public async Task<SavedCatalogReference> ResolveAsync(SessionSnapshot session, CatalogKind kind, int id,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var entity = CatalogOperations.EntityName(kind);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            Task<IManagedCatalogRow>? request = null;
            if (!sessionClient.TryRunIfCurrent(session, () => request = ReadAsync(kind, id, cancellationToken)))
                throw Retired();

            var row = await request!.ConfigureAwait(false);
            return row.Id == id && row.Kind == kind
                ? new(kind, id, row.IsActive ? SavedCatalogStatus.Active : SavedCatalogStatus.Inactive, row.Code, row.Name)
                : new(kind, id, SavedCatalogStatus.Unavailable);
        }
        catch (ClientApiException error) when (error.HttpStatus == 404 && error.Code == $"{entity}.NotFound")
        {
            return new(kind, id, SavedCatalogStatus.Missing);
        }
        catch (ClientApiException)
        {
            return new(kind, id, SavedCatalogStatus.Unavailable);
        }
        finally
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sessionClient.Current is not { } current || current.Generation != session.Generation
                || current.Identity.UserId != session.Identity.UserId || current.Profile != session.Profile)
                throw Retired();
        }

        OperationCanceledException Retired() => new("The catalog reference belongs to a retired session.", cancellationToken);
    }

    private async Task<IManagedCatalogRow> ReadAsync(CatalogKind kind, int id, CancellationToken cancellationToken) =>
        kind switch
        {
            CatalogKind.Customers => await reader.GetCustomerAsync(id, cancellationToken).ConfigureAwait(false),
            CatalogKind.Warehouses => await reader.GetWarehouseAsync(id, cancellationToken).ConfigureAwait(false),
            CatalogKind.Employees => await reader.GetEmployeeAsync(id, cancellationToken).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
}
