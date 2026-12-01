using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

public sealed class HoveredEditorLifecycleTests
{
    public enum Transition { CloseDocument, FloatDocument, CloseWindow }

    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, Transition.CloseDocument)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, Transition.FloatDocument)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, Transition.CloseWindow)]
    [InlineData(DataGridVisualLayoutMode.Nested, Transition.CloseDocument)]
    [InlineData(DataGridVisualLayoutMode.Nested, Transition.FloatDocument)]
    [InlineData(DataGridVisualLayoutMode.Nested, Transition.CloseWindow)]
    public void HoveredQuantityEditorSurvivesHostTransition(DataGridVisualLayoutMode mode, Transition transition)
    {
        var window = new MainWindow(LaunchOptions.Default with { Renderer = mode });
        try
        {
            window.Show();
            Pump();
            var dock = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<DockFactory>(dock.Factory);
            var root = Assert.IsAssignableFrom<IRootDock>(dock.Layout);
            var document = factory.Documents.Values.Single(d => d.Session.Lines.Count == 10_000);
            var other = factory.Documents.Values.Single(d => d != document);
            var grid = window.GetVisualDescendants().OfType<SalesGridView>().Single(v => v.IsEffectivelyVisible).Grid;
            var presenter = grid.GetVisualDescendants().OfType<DataGridRowsPresenter>().Single(p => p.OwningGrid == grid);
            var header = grid.GetVisualDescendants().OfType<DataGridColumnHeader>().Single(h => Equals(h.Content, grid.Columns[2].Header));
            var column = header.TranslatePoint(new Point(header.Bounds.Width / 2, 0), window)!.Value;
            var row = presenter.TranslatePoint(new Point(0, grid.RowHeight / 2), window)!.Value;
            var point = new Point(column.X, row.Y);
            window.MouseMove(point);
            Click();
            Click();
            var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), box => box.IsEffectivelyVisible);
            window.MouseMove(point + new Vector(3, 0));
            Pump();
            Assert.True(editor.IsFocused && editor.IsPointerOver);
            Assert.Same(document.Session.Lines[0], editor.DataContext);
            Assert.Same(grid.Columns[2], grid.CurrentColumn);

            switch (transition)
            {
                case Transition.CloseDocument:
                    factory.CloseDockable(document);
                    Pump();
                    Assert.True(document.Session.IsDisposed);
                    Assert.False(other.Session.IsDisposed);
                    break;
                case Transition.FloatDocument:
                    factory.FloatDockable(document);
                    Pump();
                    Assert.Equal(document.Session.DocumentId, Assert.Single(factory.CaptureLayout(root).FloatingDocuments));
                    Assert.False(document.Session.IsDisposed);
                    break;
                case Transition.CloseWindow:
                    window.Close();
                    Pump();
                    Assert.False(window.IsVisible);
                    Assert.True(document.Session.IsDisposed && other.Session.IsDisposed);
                    break;
            }

            void Click()
            {
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Pump();
            }
        }
        finally
        {
            if (window.IsVisible)
                window.Close();
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }
}
