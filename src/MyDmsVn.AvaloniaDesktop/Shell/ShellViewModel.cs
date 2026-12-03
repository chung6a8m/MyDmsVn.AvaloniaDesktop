using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Runtime;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal enum ShellPageKind { Workspace, Settings, Connection, Products, Catalog, Inventory, Security }

internal sealed partial class ShellViewModel(ShellLifetime lifetime) : ObservableObject
{
    public event Action<ShellPageKind>? NavigationRequested;

    [ObservableProperty]
    private int _selectedTheme;

    [ObservableProperty]
    private string _status = ShellText.Get("Starting");

    [RelayCommand]
    private void OpenWorkspace() => NavigationRequested?.Invoke(ShellPageKind.Workspace);

    [RelayCommand]
    private void OpenSettings() => NavigationRequested?.Invoke(ShellPageKind.Settings);

    [RelayCommand]
    private void OpenConnection() => NavigationRequested?.Invoke(ShellPageKind.Connection);

    [RelayCommand]
    private void OpenProducts() => NavigationRequested?.Invoke(ShellPageKind.Products);

    [RelayCommand]
    private void OpenCatalog() => NavigationRequested?.Invoke(ShellPageKind.Catalog);

    [RelayCommand]
    private void OpenInventory() => NavigationRequested?.Invoke(ShellPageKind.Inventory);

    [RelayCommand]
    private void OpenSecurity() => NavigationRequested?.Invoke(ShellPageKind.Security);

    public Task StartAsync() => lifetime.RecordStartupAsync(
        recorded => Status = ShellText.Get(recorded ? "Ready" : "DiagnosticsUnavailable"));
}
