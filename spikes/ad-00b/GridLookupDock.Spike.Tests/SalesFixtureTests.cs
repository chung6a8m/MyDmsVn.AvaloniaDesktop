using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.DataGridConditionalFormatting;
using Avalonia.Controls.DataGridSearching;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Styling;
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
    [AvaloniaFact]
    public void SurfaceRequestsShortAndLongVietnameseProductNamesDuringDrawing()
    {
        var lines = new ObservableCollection<SalesLineVm>
        {
            new(101, "Gói") { ProductName = "Cà phê rang xay nguyên chất đóng gói dùng thử tại cửa hàng" },
            new(208, "Hộp") { ProductName = "Trà" }
        };
        var view = new SalesGridView(lines, fixture: GridFixture.Sales);
        var column = view.Grid.Columns[6];
        var accessor = Assert.IsAssignableFrom<IDataGridColumnValueAccessor<SalesLineVm, string>>(
            DataGridColumnMetadata.GetValueAccessor(column));
        var drawn = new Dictionary<Guid, string>();
        DataGridColumnMetadata.SetValueAccessor(column, new DataGridColumnValueAccessor<SalesLineVm, string>(row =>
        {
            var value = accessor.GetValue(row);
            drawn[row.LineId] = value;
            return value;
        }));
        var window = new Window { Width = 1280, Height = 480, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            var m = new GridProbe(view.Grid, lines).Snapshot();
            Assert.Equal((GridBackend.VirtualSurface, 1, 0), (m.EffectiveBackend, m.SurfaceCount, m.VisualCells));
            Assert.Contains(6, m.VisibleColumns);
            Assert.Equal(lines[0].ProductName, drawn[lines[0].LineId]);
            Assert.Equal(lines[1].ProductName, drawn[lines[1].LineId]);
            output.WriteLine($"backend={m.EffectiveBackend} plans={m.RenderPlanCount} width={m.CellsWidth} drawn={string.Join('|', drawn.Values)}");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("visible-template", true)]
    [InlineData("hidden-template", false)]
    [InlineData("binding-source", true)]
    [InlineData("grid-cell-theme", true)]
    [InlineData("column-cell-theme", true)]
    [InlineData("auto", true)]
    [InlineData("size-to-cells", true)]
    [InlineData("conditional-format", true)]
    [InlineData("search-highlight", true)]
    [InlineData("search-no-highlight", false)]
    [InlineData("cell-prepared", true)]
    [InlineData("cell-clearing", true)]
    public void OneFeatureCanChangeTheBackendOfTheWholeGrid(string feature, bool fallback)
    {
        var lines = new ObservableCollection<SalesLineVm> { new(101, "Gói"), new(101, "Gói", gift: true) };
        var view = new SalesGridView(lines, fixture: GridFixture.Sales);
        var grid = view.Grid;
        switch (feature)
        {
            case "visible-template":
            case "hidden-template":
                grid.Columns.Add(new DataGridTemplateColumn
                {
                    Header = "Template", IsVisible = feature == "visible-template",
                    CellTemplate = new FuncDataTemplate<SalesLineVm>((line, _) => new TextBlock { Text = line?.Unit })
                });
                break;
            case "binding-source":
                ((DataGridTextColumn)grid.Columns[6]).Binding = new ReflectionBinding(nameof(SalesLineVm.ProductName))
                {
                    Source = lines[0], Mode = BindingMode.OneWay
                };
                break;
            case "grid-cell-theme": grid.CellTheme = new ControlTheme(typeof(DataGridCell)); break;
            case "column-cell-theme": grid.Columns[6].CellTheme = new ControlTheme(typeof(DataGridCell)); break;
            case "auto": grid.Columns[6].Width = DataGridLength.Auto; break;
            case "size-to-cells": grid.Columns[6].Width = DataGridLength.SizeToCells; break;
            case "conditional-format":
                grid.ConditionalFormattingModel.Apply([new ConditionalFormattingDescriptor("gift",
                    ConditionalFormattingOperator.Equals, propertyPath: nameof(SalesLineVm.Gift), value: true)]);
                break;
            case "search-highlight":
            case "search-no-highlight":
                grid.SearchModel.HighlightMode = feature == "search-highlight" ? SearchHighlightMode.TextAndCell : SearchHighlightMode.None;
                grid.SearchModel.Apply([new SearchDescriptor("Gói")]);
                break;
            case "cell-prepared": grid.CellPrepared += (_, _) => { }; break;
            case "cell-clearing": grid.CellClearing += (_, _) => { }; break;
            default: throw new ArgumentOutOfRangeException(nameof(feature));
        }
        var window = new Window { Width = 960, Height = 480, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            var m = new GridProbe(grid, lines).Snapshot();
            output.WriteLine($"feature={feature} requested={m.RequestedMode} backend={m.EffectiveBackend} fallback={m.Fallback} " +
                $"logical={m.LogicalRows} width={m.CellsWidth} columns={string.Join(',', m.VisibleColumns)} rowless={m.Rowless} " +
                $"surface={m.SurfaceCount} plans={m.RenderPlanCount} populated={m.PopulatedCells} attached={m.VisualCells}");
            Assert.Equal((2, lines[0].LineId, lines[1].LineId), (m.LogicalRows, m.FirstLineId, m.LastLineId));
            Assert.True(m.CellsWidth > 0);
            Assert.NotEmpty(m.VisibleColumns);
            Assert.Equal(DataGridVisualLayoutMode.Virtualized, m.RequestedMode);
            Assert.Equal(fallback, m.Fallback);
            if (fallback)
            {
                Assert.Equal((GridBackend.Flat, 0), (m.EffectiveBackend, m.SurfaceCount));
                Assert.True(m.PopulatedCells >= 16 && m.VisualCells > 0);
            }
            else
            {
                Assert.Equal((GridBackend.VirtualSurface, 1, 0, 0), (m.EffectiveBackend, m.SurfaceCount, m.OwnedCells, m.VisualCells));
                Assert.True(m.RenderPlanCount >= m.VisibleColumns.Count);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("virtualized", "vi-VN", "1,25", GridBackend.VirtualSurface)]
    [InlineData("nested", "en-US", "1.25", GridBackend.Nested)]
    public void RepresentativeDocumentShowsDistinctSalesValues(string renderer, string culture, string qty, GridBackend backend)
    {
        var options = LaunchOptions.Parse(["--fixture", "sales", "--renderer", renderer, "--editor-culture", culture]);
        var window = new MainWindow(options);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            var factory = Assert.IsType<DockFactory>(Assert.Single(window.GetVisualDescendants().OfType<DockControl>()).Factory);
            Assert.Equal(2, factory.Documents.Count);
            Assert.All(factory.Documents.Values, doc => Assert.Equal(10_000, doc.Session.Lines.Count));
            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var lines = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            var metrics = new GridProbe(grid, lines).Snapshot();
            Assert.Equal(backend, metrics.EffectiveBackend);
            Assert.False(metrics.Fallback);
            Assert.Equal(8, grid.Columns.Count);
            Assert.Equal(lines[0].ProductId, lines[1].ProductId);
            Assert.NotEqual(lines[0].LineId, lines[1].LineId);
            var values = grid.Columns.Select(c => DataGridColumnMetadata.GetValueAccessor(c).GetValue(lines[0])).ToArray();
            Assert.Equal(new object?[] { 101, "Gói", qty, "0", false, "CF-01", "Cà phê rang xay nguyên chất đóng gói dùng thử tại cửa hàng", 9_007_199_254_740_993L }, values);
            Assert.Equal("Trà", DataGridColumnMetadata.GetValueAccessor(grid.Columns[6]).GetValue(lines[2]));
            Assert.Equal(0L, DataGridColumnMetadata.GetValueAccessor(grid.Columns[7]).GetValue(lines[1]));
            if (backend == GridBackend.Nested)
            {
                var labels = grid.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text);
                Assert.Contains("Trà", labels);
                Assert.Contains((string)values[6]!, labels);
            }
            output.WriteLine($"renderer={renderer} culture={culture} values={string.Join('|', values)} backend={metrics.EffectiveBackend} plans={metrics.RenderPlanCount}");
        }
        finally { window.Close(); }
    }
}
