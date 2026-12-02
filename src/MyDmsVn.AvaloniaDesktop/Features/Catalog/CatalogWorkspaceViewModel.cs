using CommunityToolkit.Mvvm.ComponentModel;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Catalog;

internal sealed partial class CatalogWorkspaceViewModel : ObservableObject, IDisposable
{
    [ObservableProperty] private CatalogPageViewModel? _selectedPage;

    public CatalogWorkspaceViewModel(ISessionClient session, IReadApi reads, ICatalogMaintenance maintenance)
    {
        Pages =
        [
            new(CatalogKind.Customers, session, reads, maintenance),
            new(CatalogKind.Warehouses, session, reads, maintenance),
            new(CatalogKind.Employees, session, reads, maintenance)
        ];
        _selectedPage = Pages[0];
    }

    public IReadOnlyList<CatalogPageViewModel> Pages { get; }
    public bool HasChanges => Pages.Any(page => page.HasChanges);
    public bool HasUnsavedChanges => Pages.Any(page => page.HasUnsavedChanges);
    public void Activate() => SelectedPage?.Activate();

    partial void OnSelectedPageChanged(CatalogPageViewModel? value) => value?.Activate();

    public void Dispose()
    {
        foreach (var page in Pages)
            page.Dispose();
    }
}
