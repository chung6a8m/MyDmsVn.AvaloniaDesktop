using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using GridLookupDock.Spike.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessAppBuilder))]

namespace GridLookupDock.Spike.Tests;

public sealed class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
