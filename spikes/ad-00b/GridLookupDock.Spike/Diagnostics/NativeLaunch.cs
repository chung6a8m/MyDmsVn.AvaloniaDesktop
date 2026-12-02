using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Diagnostics;

public static class NativeLaunch
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };

    private static bool CoversInitialViewport(DataGrid grid, GridMetrics snapshot)
    {
        var count = snapshot.VisibleColumns.Count;
        if (count == 0 || count > grid.Columns.Count || !snapshot.VisibleColumns.SequenceEqual(Enumerable.Range(0, count)))
            return false;
        // All fixture columns have explicit DIP widths; at origin the last header straddles the cells edge.
        var end = grid.Columns.Take(count).Sum(column => column.Width.Value);
        var start = end - grid.Columns[count - 1].Width.Value;
        return Math.Abs(snapshot.CellsWidth - snapshot.Viewport.Width) < grid.Columns.Min(column => column.Width.Value)
            && start <= snapshot.CellsWidth + 1 && (count == grid.Columns.Count || end >= snapshot.CellsWidth - 1)
            && (snapshot.LogicalRows == snapshot.TotalRows || snapshot.LogicalRows * grid.RowHeight >= snapshot.Viewport.Height - 1)
            && snapshot.LogicalRows <= Math.Ceiling(snapshot.Viewport.Height / grid.RowHeight) + 2;
    }

    public static void Observe(Window window, LaunchOptions options, string report, Action<int> shutdown)
    {
        var identity = GridAssemblyIdentity();
        var clientIdentity = ClientAssemblyIdentity();
        var watch = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        GridMetrics? last = null;
        int columns = 0;
        string? culture = null;
        string waiting = "Waiting for the primary Sales document";
        void Write(string outcome, string? error)
        {
            var data = JsonSerializer.SerializeToNode(last, Json)?.AsObject() ?? new JsonObject();
            data["schemaVersion"] = 1;
            data["scenario"] = "native-launch";
            data["outcome"] = outcome;
            data["error"] = error;
            data["runtimeIdentifier"] = RuntimeInformation.RuntimeIdentifier;
            data["runtime"] = RuntimeInformation.FrameworkDescription;
            data["os"] = RuntimeInformation.OSDescription;
            data["processArchitecture"] = RuntimeInformation.ProcessArchitecture.ToString();
            data["editorCulture"] = culture;
            data["totalColumns"] = columns;
            data["fixture"] = options.Fixture.ToString();
            data["assembly"] = JsonSerializer.SerializeToNode(identity, Json);
            data["clientAssembly"] = JsonSerializer.SerializeToNode(clientIdentity, Json);
            data["window"] = JsonSerializer.SerializeToNode(new { window.ClientSize.Width, window.ClientSize.Height, window.RenderScaling }, Json);
            data["millisecondsSinceProbeStart"] = watch.ElapsedMilliseconds;
            File.WriteAllText(report + ".tmp", data.ToJsonString(Json).Replace("\r\n", "\n") + "\n");
            File.Move(report + ".tmp", report, overwrite: true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        Write("PENDING", waiting);
        window.Closed += (_, _) => timer.Stop();
        timer.Tick += (_, _) =>
        {
            try
            {
                var view = window.GetVisualDescendants().OfType<SalesGridView>().FirstOrDefault(v => v.IsEffectivelyVisible);
                if (view?.Grid.ItemsSource is IReadOnlyList<SalesLineVm> lines && lines.Count == options.Rows)
                {
                    var grid = view.Grid;
                    columns = grid.Columns.Count;
                    culture = lines[0].Culture.Name;
                    waiting = "Waiting for the owned rows presenter";
                    if (grid.GetVisualDescendants().OfType<DataGridRowsPresenter>().Any(p => ReferenceEquals(p.OwningGrid, grid)))
                    {
                        last = new GridProbe(grid, lines).Snapshot();
                        waiting = "Waiting for visible primary slots, column headers and completed renderer layout";
                        if (last.Fallback)
                            throw new InvalidOperationException("The requested renderer entered retained fallback.");
                        bool displayReady = columns == (options.Fixture == GridFixture.Sales ? 8 : 40)
                            && last.LogicalRows > 0 && last.LogicalRows <= lines.Count
                            && last.FirstSlot == 0 && last.LastSlot == last.LogicalRows - 1
                            && last.FirstLineId == lines[0].LineId && last.LastLineId == lines[last.LastSlot].LineId
                            && CoversInitialViewport(grid, last)
                            && last.CellsWidth > 0 && last.Viewport.Height > 0 && last.Viewport.Width > 0
                            && double.IsFinite(last.Extent.Width) && last.Extent.Width > 0
                            && double.IsFinite(last.Extent.Height) && last.Extent.Height > 0
                            && (last.LogicalRows == lines.Count || last.Extent.Height > last.Viewport.Height)
                            && last.Offset.X == 0 && last.Offset.Y == 0
                            && last.OwnedRows <= Math.Ceiling(window.ClientSize.Height / 32) + 2;
                        bool rendererReady = options.Renderer == DataGridVisualLayoutMode.Nested
                            && last.EffectiveBackend == GridBackend.Nested && !last.Rowless && last.SurfaceCount == 0
                            && last.DisplayedRowControls > 0 && last.VisualCells > 0 && last.PopulatedCells > 0;
                        if (displayReady && rendererReady && culture == options.EditorCulture.Name)
                        {
                            timer.Stop();
                            Write("PASS", null);
                            shutdown(0);
                            return;
                        }
                    }
                }
                if (watch.Elapsed > TimeSpan.FromSeconds(30))
                    throw new TimeoutException(waiting);
                // Leave the last completed observation on disk even if the native event loop later hangs.
                Write("PENDING", waiting);
            }
            catch (Exception error)
            {
                timer.Stop();
                Console.Error.WriteLine(error);
                try { Write("ERROR", error.ToString()); }
                finally { shutdown(2); }
            }
        };
        timer.Start();
    }

    internal static object GridAssemblyIdentity() => AssemblyIdentity(typeof(DataGrid).Assembly);
    internal static object ClientAssemblyIdentity() => AssemblyIdentity(typeof(App).Assembly);

    private static object AssemblyIdentity(Assembly assembly)
    {
        using var stream = File.OpenRead(assembly.Location);
        return new
        {
            assembly.FullName,
            informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(stream))
        };
    }
}
