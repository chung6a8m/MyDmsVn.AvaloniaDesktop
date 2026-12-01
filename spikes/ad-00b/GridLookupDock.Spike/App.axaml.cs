using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GridLookupDock.Spike.Diagnostics;

namespace GridLookupDock.Spike;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
            if (desktop.Args is ["--native-probe", var report])
                NativeLaunch.Observe(desktop.MainWindow, desktop, report);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
