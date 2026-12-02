using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Lookup;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class LaunchOptionsTests(ITestOutputHelper output)
{
    [Fact]
    public void InteractiveDefaultUsesCandidateAndVietnamese()
    {
        var options = LaunchOptions.Parse([]);
        Assert.Equal(DataGridVisualLayoutMode.Virtualized, options.Renderer);
        Assert.Equal("vi-VN", options.EditorCulture.Name);
        Assert.Null(options.Report);
    }

    [Fact]
    public void ExplicitOptionsInAnyOrder()
    {
        var options = LaunchOptions.Parse(["--native-probe", "snapshot.json", "--editor-culture", "en-US", "--renderer", "nested"]);
        Assert.Equal(Path.GetFullPath("snapshot.json"), options.Report);
        Assert.Equal(DataGridVisualLayoutMode.Nested, options.Renderer);
        Assert.Equal("en-US", options.EditorCulture.Name);
    }

    [Theory]
    [InlineData("--fixture unknown")]
    [InlineData("--fixture")]
    [InlineData("--fixture sales --fixture stress")]
    [InlineData("--unknown value")]
    [InlineData("--native-probe")]
    [InlineData("--renderer flat")]
    [InlineData("--native-probe --renderer nested")]
    [InlineData("--editor-culture fr-FR")]
    [InlineData("--editor-culture")]
    [InlineData("--renderer virtualized --renderer nested")]
    [InlineData("--editor-culture vi-VN --editor-culture en-US")]
    [InlineData("--native-probe a --native-probe b")]
    public void RejectsMalformedArguments(string arguments) =>
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(arguments.Split(' ')));

    [AvaloniaTheory]
    [InlineData("nested", "en-US")]
    [InlineData("virtualized", "vi-VN")]
    public async Task DockDocumentUsesSelectedRendererAndCulture(string renderer, string culture)
    {
        var options = LaunchOptions.Parse(["--renderer", renderer, "--editor-culture", culture]);
        var window = new MainWindow(options);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var grid = window.GetVisualDescendants().OfType<SalesGridView>().First(view => view.IsEffectivelyVisible).Grid;
            Assert.Equal(options.Renderer, grid.VisualLayoutMode);
            var lines = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            Assert.Equal(10_000, lines.Count);
            Assert.All(lines, line => Assert.Equal(culture, line.Culture.Name));
            var document = grid.GetVisualAncestors().OfType<SalesDocumentView>().Single();
            var button = document.FindControl<Button>("FindProduct")!;
            var flyout = Assert.IsType<Flyout>(button.Flyout);
            flyout.ShowAt(button);
            var lookupView = Assert.IsType<ProductLookupView>(flyout.Content);
            var lookup = Assert.IsType<LookupController>(lookupView.DataContext);
            await lookup.QueryAsync("trà");
            lookupView.FindControl<ListBox>("ProductResults")!.SelectedItem = lookup.Items[0];
            lookupView.FindControl<Button>("AddProduct")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(10_001, lines.Count);
            Assert.Equal(culture, lines[^1].Culture.Name);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("virtualized", "VirtualSurface", "vi-VN")]
    [InlineData("virtualized", "VirtualSurface", "en-US")]
    [InlineData("nested", "Nested", "vi-VN")]
    [InlineData("nested", "Nested", "en-US")]
    [InlineData("virtualized", "VirtualSurface", "vi-VN", "sales")]
    [InlineData("nested", "Nested", "en-US", "sales")]
    public async Task StartupReceiptFromRenderedDockDocument(string renderer, string backend, string culture, string fixture = "stress")
    {
        var options = LaunchOptions.Parse(["--renderer", renderer, "--editor-culture", culture, "--fixture", fixture]);
        var window = new MainWindow(options);
        var report = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        try
        {
            var exit = new TaskCompletionSource<int>();
            NativeLaunch.Observe(window, options, report, code => exit.TrySetResult(code));
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.Equal(0, await exit.Task.WaitAsync(TimeSpan.FromSeconds(8)));
            var receipt = File.ReadAllText(report);
            output.WriteLine(receipt);
            using var document = JsonDocument.Parse(receipt);
            var data = document.RootElement;
            Assert.Equal("PASS", data.GetProperty("outcome").GetString());
            Assert.Equal(culture, data.GetProperty("editorCulture").GetString());
            Assert.Equal(fixture == "sales" ? 8 : 40, data.GetProperty("totalColumns").GetInt32());
            Assert.Equal(backend, data.GetProperty("effectiveBackend").GetString());
            var viewport = data.GetProperty("viewport");
            var extent = data.GetProperty("extent");
            foreach (var axis in new[] { "width", "height" })
            {
                Assert.True(viewport.GetProperty(axis).GetDouble() > 0);
                Assert.True(extent.GetProperty(axis).GetDouble() > viewport.GetProperty(axis).GetDouble());
            }
            Assert.Equal(0, data.GetProperty("offset").GetProperty("x").GetDouble());
            Assert.Equal(0, data.GetProperty("offset").GetProperty("y").GetDouble());
            Assert.True(data.GetProperty("logicalRows").GetInt32() > 0);
            Assert.Equal(64, data.GetProperty("assembly").GetProperty("sha256").GetString()!.Length);
        }
        finally
        {
            window.Close();
            File.Delete(report);
        }
    }
}
