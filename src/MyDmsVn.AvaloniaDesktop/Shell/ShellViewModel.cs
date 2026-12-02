using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Runtime;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal enum ShellPageKind { Workspace, Settings }

internal sealed partial class ShellViewModel(ShellLifetime lifetime) : ObservableObject
{
    [ObservableProperty]
    private ShellPageKind _activePage;

    [ObservableProperty]
    private int _selectedTheme;

    [ObservableProperty]
    private string _status = ShellText.Get("Starting");

    [RelayCommand]
    private void OpenWorkspace() => ActivePage = ShellPageKind.Workspace;

    [RelayCommand]
    private void OpenSettings() => ActivePage = ShellPageKind.Settings;

    public Task StartAsync() => lifetime.RecordStartupAsync(
        recorded => Status = ShellText.Get(recorded ? "Ready" : "DiagnosticsUnavailable"));
}
