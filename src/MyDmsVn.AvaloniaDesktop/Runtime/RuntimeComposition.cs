using Microsoft.Extensions.DependencyInjection;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Runtime;

internal sealed class RuntimeComposition : IDisposable
{
    private readonly ServiceProvider _provider;

    public RuntimeComposition(AppPaths paths)
    {
        _provider = new ServiceCollection()
            .AddSingleton(paths)
            .AddSingleton<IWorkspaceLayoutStore>(_ => new WorkspaceLayoutStore(paths.SettingsDirectory))
            .AddSingleton<SafeDiagnostics>()
            .AddScoped<ShellLifetime>()
            .AddScoped<ShellViewModel>()
            .AddScoped<ShellWindow>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public SafeDiagnostics Diagnostics => _provider.GetRequiredService<SafeDiagnostics>();

    public ShellScope OpenShell()
    {
        var scope = _provider.CreateScope();
        try
        {
            return new ShellScope(scope, scope.ServiceProvider.GetRequiredService<ShellWindow>(),
                scope.ServiceProvider.GetRequiredService<ShellLifetime>());
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    public void Dispose() => _provider.Dispose();
}

internal sealed class ShellScope(IServiceScope scope, ShellWindow window, ShellLifetime lifetime) : IDisposable
{
    public ShellWindow Window { get; } = window;
    public ShellLifetime Lifetime { get; } = lifetime;

    public void Dispose() => scope.Dispose();
}
