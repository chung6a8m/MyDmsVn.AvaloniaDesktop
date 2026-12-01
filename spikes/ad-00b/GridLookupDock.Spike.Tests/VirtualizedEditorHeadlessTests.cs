using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

public sealed class VirtualizedEditorHeadlessTests
{
    [Fact]
    public void RuntimeLoadsSourceBackedAssemblyWithAvaloniaFriendIdentity()
    {
        var assembly = typeof(DataGrid).Assembly;
        var name = assembly.GetName();
        Assert.Equal("Avalonia.Controls.DataGrid", name.Name);
        Assert.Equal(new Version(12, 2, 0, 0), name.Version);
        Assert.Equal("c8d484a7012f9a8b", Convert.ToHexStringLower(name.GetPublicKeyToken()!));
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Assert.Equal("12.2.0-mydmsvn.1", version.Split('+')[0]);
    }

    [AvaloniaFact]
    public void HorizontalRoundTripKeepsActiveEditorAttachedAndAcceptsNextKeystroke()
    {
        var lines = new ObservableCollection<SalesLineVm>(Enumerable.Range(0, 10_000)
            .Select(i => new SalesLineVm(i % 100 + 1, "hộp", gift: i % 2 == 0)));
        var first = lines[0];
        var view = new SalesGridView(lines);
        EnableVirtualizedCandidate(view);
        var grid = view.Grid;
        var window = new Window { Width = 1280, Height = 800, Content = view };
        try
        {
            window.Show();
            Pump();
            Assert.Contains(grid.GetVisualDescendants(), v => v.GetType().Name == "DataGridVirtualCellSurface");
            grid.SelectedItem = first;
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            Assert.True(grid.BeginEdit());
            Pump();
            var editor = VisibleEditor();
            Assert.True(editor.Focus());
            var owner = editor.FindAncestorOfType<DataGridCell>();
            Assert.NotNull(owner);
            var logicalParent = owner.Parent;
            var visualParent = owner.GetVisualParent();
            int detachments = 0;
            owner.DetachedFromVisualTree += (_, _) => detachments++;
            editor.SelectAll();
            window.KeyTextInput("-");
            Pump();
            Pump();
            Assert.True(editor.IsFocused);
            Assert.Equal(("-", 1, 0), (first.QtyText, first.Qty.Caret, first.Qty.CommitCount));

            var scroll = grid.GetVisualDescendants().OfType<ScrollViewer>()
                .Single(s => s.Name == "PART_ScrollViewer" && s.TemplatedParent == grid);
            scroll.Offset = new Vector(scroll.Extent.Width, scroll.Offset.Y);
            Pump();
            Assert.True(scroll.Offset.X > 0);
            scroll.Offset = new Vector(0, scroll.Offset.Y);
            Pump();
            Assert.Equal(0, scroll.Offset.X);
            window.KeyTextInput("7");
            Pump();
            Assert.Equal((true, "-7", "-7", 2, 2, 0, 0),
                (editor.IsFocused, editor.Text, first.QtyText, editor.CaretIndex, first.Qty.Caret,
                 first.Qty.CommitCount, detachments));

            grid.Columns[0].Width = new DataGridLength(200);
            window.Width = 900;
            Pump();
            Assert.Same(editor, VisibleEditor());
            Assert.Same(logicalParent, owner.Parent);
            Assert.Same(visualParent, owner.GetVisualParent());
            Assert.Same(first, editor.DataContext);
            Assert.Equal($"Sales-{first.LineId:N}-2", AutomationProperties.GetAutomationId(editor));
            Assert.True(editor.IsFocused);
            Assert.Equal(0, detachments);

            editor.SelectAll();
            window.KeyTextInput("7");
            Press(Key.Tab);
            var priceEditor = VisibleEditor();
            Assert.NotSame(editor, priceEditor);
            Assert.Same(first, priceEditor.DataContext);
            Assert.True(priceEditor.IsFocused);
            Assert.Equal($"Sales-{first.LineId:N}-3", AutomationProperties.GetAutomationId(priceEditor));
            Assert.Equal(1, first.Qty.CommitCount);
            Assert.Null(owner.GetVisualParent());
            Assert.Single(grid.GetVisualDescendants().OfType<DataGridCell>());
            Press(Key.Escape);
            Assert.False(first.UnitPrice.IsEditing);
            Assert.Equal(0, first.UnitPrice.CommitCount);
            Assert.DoesNotContain(grid.GetVisualDescendants().OfType<TextBox>(), box => box.IsEffectivelyVisible);
            // Escape cancels the cell. Ending the row transaction releases its compatibility cells.
            Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, true));
            Pump();
            Assert.Empty(grid.GetVisualDescendants().OfType<DataGridCell>());
        }
        finally
        {
            window.Close();
        }

        TextBox VisibleEditor() =>
            Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), box => box.IsEffectivelyVisible);

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        void Press(Key key)
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            Pump();
        }
    }

    private static void EnableVirtualizedCandidate(SalesGridView view)
    {
        var flat = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Flat.xaml");
        view.Styles.Add(new StyleInclude(flat) { Source = flat });
        Assert.True(view.TryFindResource("DataGridFlatTheme", out var theme));
        var grid = view.Grid;
        grid.Theme = Assert.IsType<ControlTheme>(theme);
        grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        grid.VisualLayoutMode = DataGridVisualLayoutMode.Virtualized;
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            string path = i switch
            {
                1 => nameof(SalesLineVm.Unit),
                2 => nameof(SalesLineVm.QtyText),
                3 => nameof(SalesLineVm.UnitPriceText),
                4 => nameof(SalesLineVm.Gift),
                _ => nameof(SalesLineVm.ProductId)
            };
            ((DataGridBoundColumn)grid.Columns[i]).Binding = new ReflectionBinding(path)
            {
                Mode = i == 4 ? BindingMode.TwoWay : BindingMode.OneWay
            };
            IDataGridColumnValueAccessor accessor = i switch
            {
                1 => new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.Unit),
                2 => new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.QtyText),
                3 => new DataGridColumnValueAccessor<SalesLineVm, string>(row => row.UnitPriceText),
                4 => new DataGridColumnValueAccessor<SalesLineVm, bool>(row => row.Gift, (row, value) => row.Gift = value),
                _ => new DataGridColumnValueAccessor<SalesLineVm, int>(row => row.ProductId)
            };
            DataGridColumnMetadata.SetValueAccessor(grid.Columns[i], accessor);
        }
    }
}
