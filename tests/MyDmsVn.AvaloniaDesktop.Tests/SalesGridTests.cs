using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class SalesGridTests
{
    private static readonly Product Tea = new(205, "TEA", "Trà", true, "Hộp", null);
    private static readonly Product Rice = new(206, "RICE", "Gạo", true, "Kg", null);

    [AvaloniaFact]
    public void FirstCharacterAndTabCommitProductOnlyOnTheCurrentLine()
    {
        using var screen = new Screen();
        var before = screen.Original.Raw;
        Assert.Equal(DataGridVisualLayoutMode.Nested, screen.Grid.VisualLayoutMode);
        screen.Window.KeyTextInput("t");
        screen.Pump();
        Assert.Equal("t", screen.Editor.Text);
        screen.Provider.Finish("t", Tea, Rice);
        screen.Pump();
        screen.Key(Key.Down);
        Assert.Equal(before, screen.Original.Raw);
        screen.Key(Key.Tab);
        Assert.Equal(before with { ProductId = 205, ProductCode = "TEA", ProductName = "Trà", Unit = "Hộp" },
            screen.Original.Raw);
        Assert.Equal(100, screen.Lines[1].Raw.ProductId);
        Assert.Same(screen.Grid.Columns[2], screen.Grid.CurrentColumn);
        Assert.Same(screen.Original, screen.Editor.DataContext);
    }

    [AvaloniaFact]
    public void ResponseFromDeletedLineCannotCommitToAnotherLine()
    {
        using var screen = new Screen();
        screen.Window.KeyTextInput("old");
        screen.Pump();
        var deleted = screen.Original;
        screen.Lines.Remove(deleted);
        Assert.True(screen.Provider.TokenFor("old").IsCancellationRequested);
        screen.Select(screen.Lines[0], 0);
        screen.Window.KeyTextInput("TEA");
        screen.Pump();
        screen.Provider.Finish("TEA", Tea);
        screen.Provider.Finish("old", Rice);
        screen.Pump();
        screen.Key(Key.Enter);
        Assert.Equal(100, deleted.Raw.ProductId);
        Assert.Equal(205, screen.Lines[0].Raw.ProductId);
    }

    [AvaloniaFact]
    public void ClickingAResultCommitsAfterPointerRelease()
    {
        using var screen = new Screen();
        screen.Window.KeyTextInput("r");
        screen.Pump();
        screen.Provider.Finish("r", Rice);
        screen.Pump();
        var content = Assert.Single(screen.Window.OpenedPopups).Child!;
        var result = Assert.Single(content.GetVisualDescendants().OfType<ListBoxItem>());
        var point = result.TranslatePoint(new Point(12, result.Bounds.Height / 2), screen.Window)!.Value;
        screen.Window.MouseMove(point);
        screen.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(100, screen.Original.Raw.ProductId);
        screen.Window.MouseUp(point, MouseButton.Left);
        screen.Pump();
        Assert.Equal(206, screen.Original.Raw.ProductId);
        Assert.Empty(screen.Window.OpenedPopups);
    }

    [AvaloniaFact]
    public void IncompleteDecimalAndCaretSurviveReopeningEditorAndEscapeRestoresOriginal()
    {
        using var screen = new Screen();
        var before = screen.Original.Raw;
        screen.Select(screen.Original, 2);
        screen.Key(Key.F2);
        screen.Editor.SelectAll();
        screen.Window.KeyTextInput("12,");
        screen.Pump();
        screen.Editor.CaretIndex = 1;
        Assert.Equal("12,", screen.Original.Raw.Quantity);
        Assert.False(screen.View.TryCommitEditing());
        Assert.True(screen.Toolbar.Focus());
        screen.Pump();
        screen.Select(screen.Original, 2);
        screen.Key(Key.F2);
        Assert.Equal("12,", screen.Editor.Text);
        Assert.Equal(1, screen.Editor.CaretIndex);
        screen.Key(Key.Escape);
        Assert.Equal(before, screen.Original.Raw);
    }

    private sealed class ProductReader : IProductReader
    {
        private readonly Dictionary<string, (TaskCompletionSource<ReadPage<Product>> Result, CancellationToken Token)> _requests = [];

        public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken)
        {
            Assert.False(query.IncludeInactive);
            var result = new TaskCompletionSource<ReadPage<Product>>();
            _requests.Add(query.Search!, (result, cancellationToken));
            return result.Task;
        }

        public CancellationToken TokenFor(string query) => _requests[query].Token;

        public void Finish(string query, params Product[] products) =>
            _requests[query].Result.SetResult(new ReadPage<Product>(products, 1, 25, products.Length));
    }

    private sealed class Screen : IDisposable
    {
        public ProductReader Provider { get; } = new();
        public ObservableCollection<SalesLineViewModel> Lines { get; } =
        [
            new(new SalesRawLine(Guid.NewGuid(), 7, 100, "OLD", "Old", "Box", "3", "12", true),
                CultureInfo.GetCultureInfo("vi-VN")),
            new(new SalesRawLine(Guid.NewGuid(), 8, 100, "OLD", "Old", "Box", "2", "15", false),
                CultureInfo.GetCultureInfo("vi-VN")),
        ];
        public SalesLineViewModel Original => Lines[0];
        public Button Toolbar { get; } = new() { Content = "Lưu" };
        public Window Window { get; }
        public SalesGridView View { get; }
        public DataGrid Grid => View.Grid;
        public TextBox Editor => Assert.IsAssignableFrom<TextBox>(Window.FocusManager!.GetFocusedElement());

        public Screen()
        {
            View = new SalesGridView(Lines, Provider);
            DockPanel.SetDock(Toolbar, Avalonia.Controls.Dock.Top);
            Window = new Window
            {
                Content = new DockPanel { Children = { Toolbar, View } },
                Height = 440,
                Width = 850,
            };
            Window.Show();
            Pump();
            Select(Original, 0);
        }

        public void Select(SalesLineViewModel row, int column)
        {
            Grid.SelectedItem = row;
            Grid.CurrentColumn = Grid.Columns[column];
            Grid.ScrollIntoView(row, Grid.CurrentColumn);
            Grid.Focus();
            Pump();
        }

        public void Key(Key key)
        {
            Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            Pump();
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        public void Dispose() => Window.Close();
    }
}
