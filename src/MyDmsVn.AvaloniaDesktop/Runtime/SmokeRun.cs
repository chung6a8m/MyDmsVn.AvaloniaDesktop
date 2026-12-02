using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Threading;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Runtime;

internal sealed class SmokeRun(string receiptPath)
{
    private bool _opened;
    private bool _closed;
    private bool _cancelled;

    public AppPaths Paths
    {
        get
        {
            var root = Path.Combine(Path.GetDirectoryName(receiptPath)!, "smoke-data");
            return new AppPaths(Path.Combine(root, "settings"), Path.Combine(root, "drafts"), Path.Combine(root, "logs"));
        }
    }

    public void Observe(ShellScope shell)
    {
        var window = shell.Window;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        var elapsed = new Stopwatch();
        window.Opened += (_, _) =>
        {
            elapsed.Start();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            _opened = window.IsVisible && window.HasActiveDockPage && window.Startup.IsCompletedSuccessfully;
            if (_opened || elapsed.Elapsed >= TimeSpan.FromSeconds(10))
                window.Close();
        };
        window.Closed += (_, _) =>
        {
            timer.Stop();
            _closed = !window.IsVisible;
            _cancelled = shell.Lifetime.Stopping.IsCancellationRequested;
        };
    }

    public int Complete(int exitCode)
    {
        if (exitCode == 0 && (!_opened || !_closed || !_cancelled))
            exitCode = 1;

        var assembly = typeof(App).Assembly;
        var revision = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var separator = revision?.LastIndexOf('+') ?? -1;
        var clientCommit = separator >= 0 ? revision![(separator + 1)..] : "";
        using var dll = File.OpenRead(assembly.Location);
        var clientSha256 = Convert.ToHexStringLower(SHA256.HashData(dll));
        using var output = new FileStream(receiptPath, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(output, new
        {
            schemaVersion = 1,
            opened = _opened,
            closed = _closed,
            cancelled = _cancelled,
            exitCode,
            clientCommit,
            clientSha256,
            rid = RuntimeInformation.RuntimeIdentifier,
            framework = RuntimeInformation.FrameworkDescription,
        });
        return exitCode;
    }
}
