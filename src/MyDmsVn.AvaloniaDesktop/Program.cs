using Avalonia;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 0 && (args is not ["--smoke", var path] || !Path.IsPathFullyQualified(path)))
            return 2;

        var smoke = args.Length == 0 ? null : new SmokeRun(args[1]);
        RuntimeComposition? composition = null;
        try
        {
            composition = new RuntimeComposition(smoke?.Paths ?? AppPaths.ForCurrentUser());
            int code;
            try
            {
                code = AppBuilder.Configure(() => new App(composition, smoke))
                    .UsePlatformDetect().StartWithClassicDesktopLifetime([]);
            }
            finally
            {
                // The desktop loop has ended. Keep the process alive for bounded session retirement.
                composition.ShutdownSessionsAsync().GetAwaiter().GetResult();
            }
            return smoke?.Complete(code) ?? code;
        }
        catch (Exception)
        {
            composition?.Diagnostics.Record(DiagnosticEvent.StartupFailed);
            return 1;
        }
        finally
        {
            composition?.Dispose();
        }
    }
}
