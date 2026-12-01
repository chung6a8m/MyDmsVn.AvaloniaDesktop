using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GridLookupDock.Spike.Diagnostics;

namespace GridLookupDock.Spike;

public partial class App : Application
{
    private readonly LaunchOptions _options;

    public App() : this(LaunchOptions.Default) { }
    public App(LaunchOptions options) => _options = options;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(_options);
            if (_options.Report is { } report)
                NativeLaunch.Observe(desktop.MainWindow, _options, report, code => desktop.Shutdown(code));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
