using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

public sealed class SalesFixtureTests(ITestOutputHelper output)
{
    [AvaloniaTheory]
    [InlineData("vi-VN", "1,25")]
    [InlineData("en-US", "1.25")]
    public void RepresentativeDocumentShowsDistinctSalesValues(string culture, string qty)
    {
        var options = LaunchOptions.Parse(["--fixture", "sales", "--editor-culture", culture]);
        var window = new MainWindow(options);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            var factory = Assert.IsType<DockFactory>(Assert.Single(window.GetVisualDescendants().OfType<DockControl>()).Factory);
            Assert.Equal(2, factory.Documents.Count);
            Assert.All(factory.Documents.Values, doc => Assert.Equal(100, doc.Session.Lines.Count));
            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var lines = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            var metrics = new GridProbe(grid, lines).Snapshot();
            Assert.Equal(GridBackend.Nested, metrics.EffectiveBackend);
            Assert.Equal(8, grid.Columns.Count);
            Assert.Equal(lines[0].ProductId, lines[1].ProductId);
            Assert.NotEqual(lines[0].LineId, lines[1].LineId);
            const string longName = "Cà phê rang xay nguyên chất đóng gói dùng thử tại cửa hàng";
            var first = lines[0];
            Assert.Equal(("CF-01", "Gói", qty, "0", false, "CF-01", longName, 9_007_199_254_740_993L),
                (first.ProductText, first.Unit, first.QtyText, first.UnitPriceText, first.Gift,
                    first.ProductCode, first.ProductName, first.SaleLineId));
            Assert.Equal(0L, lines[1].SaleLineId);
            var labels = grid.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("CF-01", labels);
            Assert.Contains("Trà", labels);
            Assert.Contains(longName, labels);
            output.WriteLine($"culture={culture} rows={metrics.TotalRows} columns={grid.Columns.Count} backend={metrics.EffectiveBackend}");
        }
        finally { window.Close(); }
    }
}
