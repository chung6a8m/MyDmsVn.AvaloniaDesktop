using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop;

public sealed partial class App : Application
{
    private readonly RuntimeComposition? _composition;
    private readonly SmokeRun? _smoke;

    public App() { }

    internal App(RuntimeComposition composition, SmokeRun? smoke)
    {
        _composition = composition;
        _smoke = smoke;
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && _composition is { } composition)
        {
            var shell = composition.OpenShell();
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = shell.Window;
            Dispatcher.UIThread.UnhandledException += OnUnhandledException;
            desktop.ShutdownRequested += (_, args) =>
            {
                if (shell.Window.NeedsCloseGuard)
                {
                    args.Cancel = true;
                    Dispatcher.UIThread.Post(shell.Window.Close);
                }
            };
            desktop.Exit += (_, _) =>
            {
                Dispatcher.UIThread.UnhandledException -= OnUnhandledException;
                shell.Dispose();
                composition.Diagnostics.Record(DiagnosticEvent.Shutdown);
            };
            if (_smoke is { } smoke)
                smoke.Observe(shell);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _composition!.Diagnostics.Record(DiagnosticEvent.UnhandledError);
        e.Handled = true;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown(1);
    }
}
