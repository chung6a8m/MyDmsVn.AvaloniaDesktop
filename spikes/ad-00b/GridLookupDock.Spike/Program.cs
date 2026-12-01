using Avalonia;

namespace GridLookupDock.Spike;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        LaunchOptions options;
        try
        {
            options = LaunchOptions.Parse(args);
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
        return AppBuilder.Configure(() => new App(options)).UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
}
