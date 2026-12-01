using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Diagnostics;

internal static class NativeLaunch
{
    public static void Observe(Window window, IClassicDesktopStyleApplicationLifetime desktop, string report)
    {
        var watch = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        window.Opened += (_, _) => timer.Start();
        window.Closed += (_, _) => timer.Stop();
        timer.Tick += (_, _) =>
        {
            var view = window.GetVisualDescendants().OfType<SalesGridView>()
                .FirstOrDefault(item => item.IsEffectivelyVisible);
            if (view?.Grid.ItemsSource is IReadOnlyCollection<SalesLineVm> lines)
            {
                var metrics = new GridProbe(view.Grid, lines).Snapshot();
                if (metrics.RealizedRows > 0 && metrics.VisibleColumns.Count > 0)
                {
                    timer.Stop();
                    var receipt = new
                    {
                        runtimeIdentifier = RuntimeInformation.RuntimeIdentifier,
                        runtime = RuntimeInformation.FrameworkDescription,
                        os = RuntimeInformation.OSDescription,
                        viewport = new { window.ClientSize.Width, window.ClientSize.Height, window.RenderScaling },
                        totalRows = metrics.TotalRows,
                        totalColumns = view.Grid.Columns.Count,
                        realizedRows = metrics.RealizedRows,
                        realizedCells = metrics.RealizedCells,
                        visibleColumns = metrics.VisibleColumns,
                        millisecondsSinceProcessStart = (DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalMilliseconds
                    };
                    File.WriteAllText(report, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
                    desktop.Shutdown(0);
                    return;
                }
            }
            if (watch.Elapsed > TimeSpan.FromSeconds(30))
            {
                timer.Stop();
                desktop.Shutdown(2);
            }
        };
    }
}
