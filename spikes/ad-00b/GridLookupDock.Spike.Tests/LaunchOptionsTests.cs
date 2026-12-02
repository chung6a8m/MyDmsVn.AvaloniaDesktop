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
    public void InteractiveDefaultUsesNestedSalesAndVietnamese()
    {
        var options = LaunchOptions.Parse([]);
        Assert.Equal(DataGridVisualLayoutMode.Nested, options.Renderer);
        Assert.Equal(GridFixture.Sales, options.Fixture);
        Assert.Equal(100, options.Rows);
        Assert.Equal("vi-VN", options.EditorCulture.Name);
        Assert.Null(options.Report);
    }

    [Fact]
    public void ExplicitOptionsInAnyOrder()
    {
        var options = LaunchOptions.Parse(["--native-probe", "snapshot.json", "--editor-culture", "en-US", "--renderer", "nested", "--fixture", "stress", "--rows", "10000"]);
        Assert.Equal(GridFixture.Stress, options.Fixture);
        Assert.Equal(10_000, options.Rows);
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
    [InlineData("--renderer virtualized")]
    [InlineData("--native-probe --renderer nested")]
    [InlineData("--editor-culture fr-FR")]
    [InlineData("--editor-culture")]
    [InlineData("--renderer nested --renderer nested")]
    [InlineData("--editor-culture vi-VN --editor-culture en-US")]
    [InlineData("--native-probe a --native-probe b")]
    [InlineData("--rows")]
    [InlineData("--rows 0")]
    [InlineData("--rows 10001")]
    [InlineData("--rows -1")]
    [InlineData("--rows 1.5")]
    [InlineData("--rows 5 --rows 6")]
    public void RejectsMalformedArguments(string arguments) =>
        Assert.Throws<ArgumentException>(() => LaunchOptions.Parse(arguments.Split(' ')));

    [AvaloniaTheory]
    [InlineData("en-US", null, 100)]
    [InlineData("vi-VN", "1", 1)]
    public async Task DockDocumentUsesSelectedRowCountAndCulture(string culture, string? rows, int expectedRows)
    {
        var options = LaunchOptions.Parse(rows is null
            ? ["--renderer", "nested", "--editor-culture", culture]
            : ["--renderer", "nested", "--editor-culture", culture, "--rows", rows]);
        var window = new MainWindow(options);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var grid = window.GetVisualDescendants().OfType<SalesGridView>().First(view => view.IsEffectivelyVisible).Grid;
            Assert.Equal(options.Renderer, grid.VisualLayoutMode);
            var lines = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            Assert.Equal(expectedRows, lines.Count);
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
            Assert.Equal(expectedRows + 1, lines.Count);
            Assert.Equal(culture, lines[^1].Culture.Name);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("vi-VN", "stress", "10000", 10_000, 40)]
    [InlineData("en-US", "stress", "10000", 10_000, 40)]
    [InlineData("vi-VN", "sales", "100", 100, 8)]
    [InlineData("en-US", "sales", "100", 100, 8)]
    [InlineData("en-US", "sales", "1", 1, 8)]
    public async Task StartupReceiptFromRenderedDockDocument(string culture, string fixture, string rows,
        int expectedRows, int columns)
    {
        var options = LaunchOptions.Parse(["--renderer", "nested", "--editor-culture", culture,
            "--fixture", fixture, "--rows", rows]);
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
            Assert.Equal(columns, data.GetProperty("totalColumns").GetInt32());
            Assert.Equal(expectedRows, data.GetProperty("totalRows").GetInt32());
            Assert.Equal(options.Fixture.ToString(), data.GetProperty("fixture").GetString());
            Assert.Equal("Nested", data.GetProperty("requestedMode").GetString());
            Assert.Equal("Nested", data.GetProperty("effectiveBackend").GetString());
            Assert.False(data.GetProperty("fallback").GetBoolean());
            Assert.False(data.GetProperty("rowless").GetBoolean());
            Assert.Equal(0, data.GetProperty("surfaceCount").GetInt32());
            Assert.True(data.GetProperty("populatedCells").GetInt32() > 0);
            var viewport = data.GetProperty("viewport");
            var extent = data.GetProperty("extent");
            foreach (var axis in new[] { "width", "height" })
            {
                double viewportSize = viewport.GetProperty(axis).GetDouble();
                double extentSize = extent.GetProperty(axis).GetDouble();
                Assert.True(viewportSize > 0);
                Assert.True(extentSize > 0);
                if (axis == "width" || expectedRows > 1)
                    Assert.True(extentSize > viewportSize);
            }
            Assert.Equal(0, data.GetProperty("offset").GetProperty("x").GetDouble());
            Assert.Equal(0, data.GetProperty("offset").GetProperty("y").GetDouble());
            Assert.True(data.GetProperty("logicalRows").GetInt32() > 0);
            var assembly = data.GetProperty("assembly");
            Assert.Equal("12.2.0+8ea600f0659664a1ec572716a261f6c349a02de4",
                assembly.GetProperty("informationalVersion").GetString());
            Assert.Equal("c7f760d15cc6af7fc4a787a3259558e589898fbfe0d64bb8f88d657bba68eeab",
                assembly.GetProperty("sha256").GetString());
        }
        finally
        {
            window.Close();
            File.Delete(report);
        }
    }
}
