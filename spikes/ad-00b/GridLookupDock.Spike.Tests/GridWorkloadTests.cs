using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

public sealed class GridWorkloadTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    // Named entry points allow one process per fixture/renderer in the comparison.
    [AvaloniaFact] public Task SalesVirtualized() => Run("sales", "virtualized");
    [AvaloniaFact] public Task SalesNested() => Run("sales", "nested");
    [AvaloniaFact] public Task StressVirtualized() => Run("stress", "virtualized");
    [AvaloniaFact] public Task StressNested() => Run("stress", "nested");

    private async Task Run(string fixture, string renderer)
    {
        var options = LaunchOptions.Parse(["--fixture", fixture, "--renderer", renderer, "--editor-culture", "vi-VN"]);
        var window = new MainWindow(options);
        using var process = Process.GetCurrentProcess();
        try
        {
            window.Show();
            Pump();
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<DockFactory>(host.Factory);
            var root = Assert.IsAssignableFrom<IRootDock>(host.Layout);
            var home = Assert.IsAssignableFrom<IDocumentDock>(Assert.Single(root.VisibleDockables!));
            var first = Assert.IsType<SessionDocument>(home.VisibleDockables![0]);
            var second = Assert.IsType<SessionDocument>(home.VisibleDockables[1]);
            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var lines = first.Session.Lines;
            var line = lines[0];
            Assert.Same(lines, grid.ItemsSource);
            Assert.Equal(10_000, lines.Count);
            Assert.Equal(fixture == "sales" ? 10_000 : 2, second.Session.Lines.Count);
            var probe = new GridProbe(grid, lines);
            await WaitForDraw("initial", probe);
            var assembly = typeof(DataGrid).Assembly;
            using (var stream = File.OpenRead(assembly.Location))
            {
                output.WriteLine("identity " + JsonSerializer.Serialize(new
                {
                    assembly.FullName,
                    informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(stream)),
                    RuntimeInformation.FrameworkDescription, RuntimeInformation.RuntimeIdentifier, RuntimeInformation.OSDescription
                }, Json));
            }
            var idle = Sample("idle");
            var scroll = Assert.Single(grid.GetVisualDescendants().OfType<ScrollViewer>(), s => s.TemplatedParent == grid);
            var edge = new Vector(idle.Extent.Width - idle.Viewport.Width, idle.Extent.Height - idle.Viewport.Height);
            Assert.True(edge.X > 0 && edge.Y > 0);
            foreach (var (axis, offset) in new[] { ("horizontal", new Vector(edge.X, 0)),
                ("vertical", new Vector(0, edge.Y)), ("combined", edge) })
            {
                for (int round = 1; round <= 3; round++)
                {
                    var end = Move($"{axis}-{round}-out", offset);
                    Assert.Equal(offset.X > 0, end.VisibleColumns.Contains(grid.Columns.Count - 1));
                    Assert.Equal(offset.Y > 0 ? lines[^1].LineId : idle.LastLineId, end.LastLineId);
                    var returned = Move($"{axis}-{round}-return", default);
                    Assert.Equal((0, line.LineId), (returned.FirstSlot, returned.FirstLineId));
                    Assert.Equal(idle.VisibleColumns, returned.VisibleColumns);
                }
            }

            Open(2);
            var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), b => b.IsEffectivelyVisible);
            Assert.True(editor.IsFocused);
            editor.SelectAll();
            window.KeyTextInput("4,25");
            Pump();
            Assert.Equal("4,25", line.QtyText);
            Assert.Equal(line.LineId, Sample("numeric-edit").Editor?.LineId);
            KeyStroke(Key.Enter, PhysicalKey.Enter);
            Assert.Equal((4.25m, 1), (line.Qty.Value, line.Qty.CommitCount));
            Sample("numeric-committed");
            Open(3);
            editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), b => b.IsEffectivelyVisible);
            editor.SelectAll();
            window.KeyTextInput("-");
            KeyStroke(Key.Enter, PhysicalKey.Enter);
            var error = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "CellError" && t.IsEffectivelyVisible);
            Assert.Contains("Đơn giá", error.Text);
            Assert.Equal(("-", 0), (line.UnitPriceText, line.UnitPrice.CommitCount));
            Sample("invalid-price");
            KeyStroke(Key.Escape, PhysicalKey.Escape);
            Assert.False(line.UnitPrice.IsEditing);
            Sample("price-cancelled");
            Open(4);
            Sample("gift-edit");
            KeyStroke(Key.Space, PhysicalKey.Space);
            Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, true));
            Pump();
            Assert.True(line.Gift);
            var cleanup = Sample("gift-committed");
            Assert.Null(cleanup.Editor);

            // A headless window manager does not provide a physical maximized work area.
            window.Width = 1600;
            window.Height = 900;
            Pump();
            var expanded = Sample("resize-1600x900");
            Assert.True(expanded.Viewport.Height > idle.Viewport.Height);
            window.Width = 1280;
            window.Height = 800;
            Pump();
            Assert.Equal(idle.Viewport, Sample("resize-restored").Viewport);

            factory.FloatDockable(second);
            Pump();
            Assert.Single(root.Windows!);
            Sample("float-second");
            Assert.True(host.DockManager!.ValidateDockable(second, home, DragAction.Move, DockOperation.Right, true));
            Pump();
            var split = window.GetVisualDescendants().OfType<SalesGridView>().Where(v => v.IsEffectivelyVisible).ToArray();
            Assert.Equal(2, split.Length);
            Assert.Contains(split, view => ReferenceEquals(view.Grid, grid));
            var secondGrid = Assert.Single(split, view => ReferenceEquals(view.Grid.ItemsSource, second.Session.Lines)).Grid;
            var secondProbe = new GridProbe(secondGrid, second.Session.Lines);
            await WaitForDraw("split", probe, secondProbe);
            var firstSplit = Sample("split-first");
            var secondSplit = Sample("split-second", second.Session, secondProbe);
            Assert.True(firstSplit.Viewport.Width < idle.Viewport.Width && secondSplit.Viewport.Width < idle.Viewport.Width);
            Assert.Equal(first.Session.Lines[0].LineId, firstSplit.FirstLineId);
            Assert.Equal(second.Session.Lines[0].LineId, secondSplit.FirstLineId);

            void Open(int column)
            {
                grid.SelectedItem = line;
                grid.CurrentColumn = grid.Columns[column];
                grid.Focus();
                Assert.True(grid.BeginEdit());
                Pump();
            }

            void KeyStroke(Key key, PhysicalKey physical)
            {
                window.KeyPress(key, RawInputModifiers.None, physical, null);
                window.KeyRelease(key, RawInputModifiers.None, physical, null);
                Pump();
            }

            GridMetrics Move(string phase, Vector offset)
            {
                long allocation = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                scroll.Offset = offset;
                Pump();
                var elapsed = Stopwatch.GetElapsedTime(start);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - allocation;
                var metrics = Sample(phase, elapsedMs: elapsed.TotalMilliseconds, actionAllocated: allocated);
                Assert.Equal(offset, metrics.Offset);
                return metrics;
            }

            GridMetrics Sample(string phase, DocumentSession? session = null, GridProbe? measured = null,
                double? elapsedMs = null, long? actionAllocated = null)
            {
                var metrics = (measured ?? probe).Snapshot();
                var document = session ?? first.Session;
                var firstLine = document.Lines[0];
                process.Refresh();
                output.WriteLine(JsonSerializer.Serialize(new
                {
                    phase, fixture, renderer, culture = options.EditorCulture.Name, utc = DateTimeOffset.UtcNow,
                    pid = process.Id, documentId = document.DocumentId, window.ClientSize, window.RenderScaling,
                    firstLine.LineId, firstLine.QtyText, firstLine.UnitPriceText, firstLine.Gift,
                    qtyCommits = firstLine.Qty.CommitCount, priceCommits = firstLine.UnitPrice.CommitCount,
                    elapsedMs, actionAllocated, managedEstimateBytes = GC.GetTotalMemory(false),
                    process.WorkingSet64, process.PrivateMemorySize64, metrics
                }, Json));
                Assert.Equal(options.Renderer, metrics.RequestedMode);
                Assert.False(metrics.Fallback);
                Assert.True(metrics.CellsWidth > 0 && metrics.LogicalRows > 0 && metrics.FirstLineId.HasValue);
                Assert.NotEmpty(metrics.VisibleColumns);
                if (options.Renderer == DataGridVisualLayoutMode.Virtualized)
                {
                    Assert.Equal((GridBackend.VirtualSurface, 1), (metrics.EffectiveBackend, metrics.SurfaceCount));
                    Assert.True(metrics.RenderPlanCount >= metrics.VisibleColumns.Count);
                    if (phase == "idle")
                    {
                        Assert.True(metrics.ValueCacheMisses > 0);
                        Assert.Equal((0, 0), (metrics.OwnedCells, metrics.VisualCells));
                    }
                }
                else
                {
                    Assert.Equal(GridBackend.Nested, metrics.EffectiveBackend);
                    Assert.True(metrics.PopulatedCells >= metrics.LogicalRows * grid.Columns.Count);
                }
                return metrics;
            }
        }
        finally { window.Close(); }

        // A newly hosted surface can have real row/header geometry before its first draw.
        // Wait outside all timed actions and require both current split surfaces in one frame.
        async Task WaitForDraw(string phase, params GridProbe[] grids)
        {
            var deadline = Stopwatch.StartNew();
            while (true)
            {
                Pump();
                var current = grids.Select(g => g.Snapshot()).ToArray();
                if (current.All(m => !m.Fallback && m.LogicalRows > 0 && m.VisibleColumns.Count > 0 &&
                    (options.Renderer == DataGridVisualLayoutMode.Virtualized
                        ? m.EffectiveBackend == GridBackend.VirtualSurface && m.SurfaceCount == 1 &&
                            m.ValueCacheMisses > 0 && m.RenderPlanCount >= m.VisibleColumns.Count &&
                            m.RenderPlanCount <= m.VisibleColumns.Count + 1
                        : m.EffectiveBackend == GridBackend.Nested && m.PopulatedCells > 0)))
                    return;
                if (deadline.Elapsed >= TimeSpan.FromSeconds(5))
                    Assert.Fail($"{phase} did not render its current display: {JsonSerializer.Serialize(current, Json)}");
                await Task.Delay(16);
            }
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }
}
