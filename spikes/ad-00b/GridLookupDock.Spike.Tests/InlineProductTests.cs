using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

public sealed class InlineProductTests
{
    private static readonly ProductOption Tea = new(205, "TEA", "Trà", "Hộp");
    private static readonly ProductOption Rice = new(206, "RICE", "Gạo", "Kg");

    [AvaloniaFact]
    public void FirstCharacterHighlightAndTabCommitOneTupleOnTheOriginalLine()
    {
        using var page = new Screen();
        var original = page.Original;
        var id = original.LineId;
        page.Window.KeyTextInput("t");
        page.Pump();
        Assert.Equal("t", page.Editor.Text);
        page.Provider.Finish("t", Tea, Rice);
        page.Pump();
        page.Key(Key.Down);
        Assert.Equal((100, "OLD", "Old", "Box"), Tuple(original));
        page.Key(Key.Tab);
        Assert.Equal((205, "TEA", "Trà", "Hộp"), Tuple(original));
        Assert.Equal((id, 7L, 3m, 12m, true), (original.LineId, original.SaleLineId, original.Qty.Value, original.UnitPrice.Value, original.Gift));
        Assert.Same(page.Grid.Columns[2], page.Grid.CurrentColumn);
        Assert.Same(original, page.Editor.DataContext);
    }

    [AvaloniaFact]
    public void InvalidNavigationAndTwoEscapesLeaveOriginalProductAndNumbers()
    {
        using var page = new Screen();
        page.Key(Key.F2);
        page.Editor.SelectAll();
        page.Window.KeyTextInput("missing");
        page.Pump();
        page.Provider.Finish("missing");
        page.Pump();
        page.Key(Key.Tab);
        Assert.Same(page.Grid.Columns[0], page.Grid.CurrentColumn);
        Assert.Equal("missing", page.Editor.Text);
        Assert.True(page.View.FindControl<TextBlock>("CellError")!.IsVisible);
        page.Key(Key.Escape);
        Assert.Equal("OLD", page.Editor.Text);
        page.Key(Key.Escape);
        Assert.False(page.Window.FocusManager!.GetFocusedElement() is TextBox);
        Assert.Equal((100, "OLD", "Old", "Box"), Tuple(page.Original));
        Assert.False(page.Original.UnitPrice.IsEditing);
    }

    [AvaloniaFact]
    public void FormerLineResponseCannotSupplyTheNewLinesCandidate()
    {
        using var page = new Screen();
        page.Key(Key.F2);
        page.Editor.SelectAll();
        page.Window.KeyTextInput("old request");
        page.Pump();
        page.Grid.CancelEdit(DataGridEditingUnit.Cell);
        page.Select(page.Session.Lines[1]);
        page.Key(Key.F2);
        page.Editor.SelectAll();
        page.Window.KeyTextInput("TEA");
        page.Pump();
        page.Provider.Finish("TEA", Tea);
        page.Provider.Finish("old request", Rice);
        page.Pump();
        page.Key(Key.Enter);
        Assert.Equal(100, page.Original.ProductId);
        Assert.Equal(Tea.ProductId, page.Session.Lines[1].ProductId);
    }

    [AvaloniaFact]
    public void PointerReleaseCommitsOnceAndEachNotificationSeesTheWholeProduct()
    {
        using var page = new Screen();
        page.Window.KeyTextInput("some");
        page.Pump();
        page.Provider.Finish("some", Tea, Rice);
        page.Pump();
        var editor = page.Editor;
        var popup = Assert.Single(page.Window.OpenedPopups);
        var content = Assert.IsAssignableFrom<Control>(popup.Child);
        Assert.Same(editor, popup.PlacementTarget);
        Assert.Same(page.Window, TopLevel.GetTopLevel(content));
        Assert.True(content.Bounds.Width > 0);
        var result = Assert.Single(content.GetVisualDescendants().OfType<ListBoxItem>(), item => ReferenceEquals(item.DataContext, Rice));
        Assert.False(result.Focusable);
        var seen = new List<(int, string, string, string)>();
        page.Original.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SalesLineVm.ProductId)) seen.Add(Tuple(page.Original));
        };
        var point = result.TranslatePoint(new Point(12, result.Bounds.Height / 2), page.Window)!.Value;
        page.Window.MouseMove(point);
        page.Window.MouseDown(point, MouseButton.Left);
        Assert.Same(editor, page.Editor);
        Assert.Equal(100, page.Original.ProductId);
        page.Window.MouseUp(point, MouseButton.Left);
        page.Pump();
        Assert.Equal((206, "RICE", "Gạo", "Kg"), Assert.Single(seen));
        Assert.Null(page.View.ActiveProductEdit);
        Assert.Empty(page.Window.GetVisualDescendants().OfType<ListBoxItem>());
    }

    [AvaloniaTheory]
    [InlineData("escape")]
    [InlineData("window")]
    [InlineData("document")]
    [InlineData("toolbar")]
    public void ClosingPopulatedResultsPreservesCommittedProduct(string reason)
    {
        using var page = new Screen();
        page.Window.KeyTextInput("t");
        page.Pump();
        page.Provider.Finish("t", Tea, Rice);
        page.Pump();
        var edit = Assert.IsType<ProductEditSession>(page.View.ActiveProductEdit);
        var content = Assert.Single(page.Window.OpenedPopups).Child!;
        Assert.Equal(2, content.GetVisualDescendants().OfType<ListBoxItem>().Count());
        var toolbar = page.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FindProduct");
        switch (reason)
        {
            case "escape": page.Key(Key.Escape); break;
            case "window": page.Window.Close(); break;
            case "document": page.Session.Dispose(); break;
            case "toolbar": Assert.True(toolbar.Focus()); break;
        }
        page.Pump();
        Assert.False(edit.IsPopupOpen);
        Assert.Empty(page.Window.OpenedPopups);
        Assert.Equal((100, "OLD", "Old", "Box"), Tuple(page.Original));
        if (reason == "escape")
        {
            Assert.Same(edit, page.View.ActiveProductEdit);
            Assert.Equal("OLD", page.Editor.Text);
        }
        else Assert.Null(page.View.ActiveProductEdit);
        if (reason == "toolbar") Assert.Same(toolbar, page.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void PointerSelectionRequiresMatchingGestureAndQuery(bool changeQuery)
    {
        using var page = new Screen();
        page.Window.KeyTextInput("t");
        page.Pump();
        page.Provider.Finish("t", Tea, Rice);
        page.Pump();
        var content = Assert.Single(page.Window.OpenedPopups).Child!;
        var item = Assert.Single(content.GetVisualDescendants().OfType<ListBoxItem>(), i => ReferenceEquals(i.DataContext, Tea));
        var point = item.TranslatePoint(new Point(12, item.Bounds.Height / 2), page.Window)!.Value;
        page.Window.MouseMove(point);
        page.Window.MouseDown(point, MouseButton.Left);
        page.Pump();
        if (changeQuery)
        {
            page.Window.KeyTextInput("e");
            page.Pump();
            page.Provider.Finish("te", Tea); // Same option object and same visual position.
            page.Pump();
            page.Window.MouseUp(point, MouseButton.Left);
        }
        else
        {
            page.Window.MouseDown(point, MouseButton.Right);
            page.Window.MouseUp(point, MouseButton.Right);
        }
        page.Pump();
        Assert.Equal(100, page.Original.ProductId);
        Assert.Null(page.View.ActiveProductEdit!.Candidate);
        Assert.True(page.Editor.IsFocused);
        if (!changeQuery) page.Window.MouseUp(point, MouseButton.Left);
    }

    [AvaloniaTheory]
    [InlineData(Key.F4, RawInputModifiers.None)]
    [InlineData(Key.Down, RawInputModifiers.Alt)]
    public void OpenShortcutUsesExistingTextAndRetainsInputOwnership(Key key, RawInputModifiers modifiers)
    {
        using var page = new Screen();
        page.Key(Key.F2);
        var editor = page.Editor;
        int caret = editor.CaretIndex;
        page.Key(key, modifiers);
        var edit = Assert.IsType<ProductEditSession>(page.View.ActiveProductEdit);
        Assert.True(edit.IsPopupOpen);
        Assert.Same(editor, page.Editor);
        Assert.Equal(("OLD", caret), (editor.Text, editor.CaretIndex));
        page.Provider.Finish("OLD", Tea, Rice);
        page.Pump();
        Assert.Same(editor, Assert.Single(page.Window.OpenedPopups).PlacementTarget);
        Assert.Equal(2, edit.Items.Count);
        Assert.Null(edit.Highlighted);
        Assert.Null(edit.Candidate);
        Assert.Equal(100, page.Original.ProductId);
    }

    [AvaloniaTheory]
    [InlineData(RawInputModifiers.Shift, false)]
    [InlineData(RawInputModifiers.Control, false)]
    [InlineData(RawInputModifiers.Alt, false)]
    [InlineData(RawInputModifiers.Shift, true)]
    [InlineData(RawInputModifiers.Control, true)]
    [InlineData(RawInputModifiers.Alt, true)]
    public void ModifiedEnterResolvesTheSameProductEditWithoutTraversing(RawInputModifiers modifiers, bool valid)
    {
        using var page = new Screen();
        var query = valid ? "TEA" : "missing";
        page.Window.KeyTextInput(query);
        page.Pump();
        page.Provider.Finish(query, valid ? [Tea] : []);
        page.Pump();
        var editor = page.Editor;
        int changes = 0;
        page.Original.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SalesLineVm.ProductId)) changes++;
        };
        page.Key(Key.Enter, modifiers);
        Assert.Same(page.Original, page.Grid.SelectedItem);
        Assert.Equal(200, page.Session.Lines[1].ProductId);
        if (valid)
        {
            Assert.Equal(1, changes);
            Assert.Equal((205, "TEA", "Trà", "Hộp"), Tuple(page.Original));
            Assert.Null(page.View.ActiveProductEdit);
        }
        else
        {
            Assert.Equal(0, changes);
            Assert.Equal((100, "OLD", "Old", "Box"), Tuple(page.Original));
            Assert.Same(editor, page.Editor);
            Assert.Equal(query, editor.Text);
            Assert.NotNull(page.View.ActiveProductEdit!.Error);
        }
    }

    [AvaloniaFact]
    public void ObsoleteQueryAndDuplicateExactLabelsCannotResolveOnEnter()
    {
        using var page = new Screen();
        page.Window.KeyTextInput("t");
        page.Window.KeyTextInput("e");
        page.Pump();
        page.Provider.Finish("te", Tea with { Name = "TE" }, Rice with { Name = "te" });
        page.Provider.Finish("t", Rice);
        page.Pump();
        var edit = Assert.IsType<ProductEditSession>(page.View.ActiveProductEdit);
        Assert.Equal(2, edit.Items.Count);
        Assert.Null(edit.Highlighted);
        page.Key(Key.Enter);
        Assert.NotNull(edit.Error);
        Assert.Equal("te", page.Editor.Text);
        Assert.Equal(100, page.Original.ProductId);
        page.Key(Key.Down);
        page.Key(Key.Down);
        Assert.Equal(Rice.ProductId, edit.Highlighted?.ProductId);
        page.Key(Key.Up);
        Assert.Equal(Tea.ProductId, edit.Highlighted?.ProductId);
        Assert.Null(edit.Candidate);
        page.Key(Key.Enter);
        Assert.Equal(Tea.ProductId, page.Original.ProductId);
    }

    [AvaloniaTheory]
    [InlineData("remove")]
    [InlineData("close")]
    [InlineData("toolbar")]
    public void LosingOwnershipFencesPendingRequestAndDoesNotReclaimFocus(string target)
    {
        using var page = new Screen();
        var row = page.Original;
        page.Window.KeyTextInput("later");
        page.Pump();
        var edit = Assert.IsType<ProductEditSession>(page.View.ActiveProductEdit);
        var button = page.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FindProduct");
        if (target == "remove") page.Session.Lines.Remove(row);
        if (target == "close") page.Session.Dispose();
        if (target == "toolbar") Assert.True(button.Focus());
        page.Pump();
        page.Provider.Finish("later", Rice);
        page.Pump();
        Assert.Null(page.View.ActiveProductEdit);
        Assert.False(edit.IsPopupOpen);
        Assert.Empty(edit.Items);
        Assert.Null(edit.Candidate);
        Assert.Equal((100, "OLD", "Old", "Box"), Tuple(row));
        if (target == "toolbar") Assert.Same(button, page.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public void ReverseTabPreservesDuplicateProductsAndTraversesToThePreviousGift()
    {
        using var page = new Screen();
        page.Original.ApplyProduct(Tea);
        var second = page.Session.Lines[1];
        var id = second.LineId;
        page.Select(second);
        page.Window.KeyTextInput("Trà");
        page.Pump();
        page.Provider.Finish("Trà", Tea);
        page.Pump();
        page.Key(Key.Tab, RawInputModifiers.Shift);
        Assert.Equal(id, second.LineId);
        Assert.NotEqual(page.Original.LineId, second.LineId);
        Assert.Equal((Tea.ProductId, Tea.ProductId), (page.Original.ProductId, second.ProductId));
        Assert.Same(page.Original, page.Grid.SelectedItem);
        Assert.Same(page.Grid.Columns[4], page.Grid.CurrentColumn);
        Assert.IsType<CheckBox>(page.Window.FocusManager!.GetFocusedElement());
        Assert.Equal((3m, 12m, true), (page.Original.Qty.Value, page.Original.UnitPrice.Value, page.Original.Gift));
    }

    [AvaloniaFact]
    public void ScrolledSalesViewportEditsTwoConsecutiveProductsWithKeyboard()
    {
        using var page = new Screen();
        for (var i = 2; i < 100; i++) page.Session.AddLine(1000 + i, "Box");
        var position = page.Grid.TranslatePoint(new Point(64, 180), page.Window)!.Value;
        page.Window.MouseWheel(position, new Vector(0, -12));
        page.Pump();
        var metrics = new GridProbe(page.Grid, page.Session.Lines).Snapshot();
        Assert.True(metrics.FirstSlot > 0);
        var first = page.Session.Lines[metrics.FirstSlot + 1];
        var second = page.Session.Lines[metrics.FirstSlot + 2];
        page.Select(first);
        page.Window.KeyTextInput("RICE");
        page.Pump();
        Assert.Equal(first.LineId, page.View.ActiveProductEdit?.LineId);
        page.Provider.Finish("RICE", Rice);
        page.Key(Key.Enter);
        page.Key(Key.Down);
        Assert.Same(second, page.Grid.SelectedItem);
        page.Window.KeyTextInput("TEA");
        page.Pump();
        Assert.Equal(second.LineId, page.View.ActiveProductEdit?.LineId);
        page.Provider.Finish("TEA", Tea);
        page.Key(Key.Enter);
        Assert.Equal((Rice.ProductId, Tea.ProductId), (first.ProductId, second.ProductId));
        Assert.Equal(100, page.Original.ProductId);
    }

    [AvaloniaFact]
    public void CancelledGridCommitLeavesCandidateUnappliedUntilMatchingSuccessfulEnd()
    {
        using var page = new Screen();
        page.Window.KeyTextInput("TEA");
        page.Pump();
        page.Provider.Finish("TEA", Tea);
        page.Grid.CellEditEnding += Veto;
        page.Key(Key.Enter);
        Assert.Equal(100, page.Original.ProductId);
        Assert.Equal(Tea, page.View.ActiveProductEdit?.Candidate);
        Assert.Equal("TEA", page.Editor.Text);
        page.Grid.CellEditEnding -= Veto;
        page.Key(Key.Enter);
        Assert.Equal(Tea.ProductId, page.Original.ProductId);
        Assert.Null(page.View.ActiveProductEdit);

        static void Veto(object? sender, DataGridCellEditEndingEventArgs e) => e.Cancel = true;
    }

    [AvaloniaFact]
    public void AddBlankLineStartsProductEditAndBecomesSubmittableOnSelection()
    {
        using var page = new Screen();
        var add = page.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AddLine");
        var point = add.TranslatePoint(new Point(12, 10), page.Window)!.Value;
        page.Window.MouseDown(point, MouseButton.Left);
        page.Window.MouseUp(point, MouseButton.Left);
        page.Pump();
        var row = page.Session.Lines.Last();
        Assert.Equal(0, row.ProductId);
        Assert.Same(row, page.Editor.DataContext);
        page.Window.KeyTextInput("TEA");
        page.Provider.Finish("TEA", Tea);
        page.Key(Key.Enter);
        Assert.Equal(Tea.ProductId, SubmittedLines.Capture(page.Session.Lines).Lines.Last().ProductId);
    }

    [AvaloniaFact]
    public void BlankDraftCannotBeSubmitted()
    {
        using var session = new DocumentSession(Guid.NewGuid());
        session.AddLine(0, "");
        Assert.Throws<InvalidOperationException>(() => SubmittedLines.Capture(session.Lines));
    }

    private static (int, string, string, string) Tuple(SalesLineVm row) =>
        (row.ProductId, row.ProductCode, row.ProductName, row.Unit);

    private sealed class Provider : IProductLookup
    {
        private readonly Dictionary<string, TaskCompletionSource<IReadOnlyList<ProductOption>>> _requests = new();
        public Task<IReadOnlyList<ProductOption>> SearchAsync(string query, CancellationToken token)
        {
            var result = new TaskCompletionSource<IReadOnlyList<ProductOption>>();
            _requests[query] = result;
            return result.Task; // Deliberately complete even after cancellation.
        }
        public void Finish(string query, params ProductOption[] options) => _requests[query].SetResult(options);
    }

    private sealed class Screen : IDisposable
    {
        public Provider Provider { get; } = new();
        public DocumentSession Session { get; }
        public SalesLineVm Original => Session.Lines[0];
        public Window Window { get; }
        public SalesGridView View { get; }
        public DataGrid Grid => View.Grid;
        public TextBox Editor => Assert.IsAssignableFrom<TextBox>(Window.FocusManager!.GetFocusedElement());

        public Screen()
        {
            Session = new(Guid.NewGuid(), Provider);
            Session.AddLine(100, "Box", 3, 12, true, "OLD", "Old", 7);
            Session.AddLine(200, "Each");
            var doc = new SalesDocumentView(Session, () => { }, DataGridVisualLayoutMode.Nested, GridFixture.Sales);
            Window = new Window { Content = doc, Height = 520, Width = 850 };
            Window.Show();
            Pump();
            View = doc.GetVisualDescendants().OfType<SalesGridView>().Single();
            Select(Original);
        }

        public void Select(SalesLineVm row)
        {
            Grid.SelectedItem = row;
            Grid.CurrentColumn = Grid.Columns[0];
            Grid.ScrollIntoView(row, Grid.CurrentColumn);
            Grid.Focus();
            Pump();
        }

        public void Key(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.KeyPress(key, modifiers, PhysicalKey.None, null);
            Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
            Pump();
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        public void Dispose()
        {
            Window.Close();
            Session.Dispose();
        }
    }
}
