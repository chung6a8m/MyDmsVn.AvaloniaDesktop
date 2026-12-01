using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Lookup;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

public sealed class DockLifecycleTests
{
    [AvaloniaTheory]
    [InlineData("-")]
    [InlineData("7")]
    public void FloatAndRedock_PreservesSessionRawTextAndLineIdentity(string raw)
    {
        using var screen = new DockScreen();
        var line = screen.First.Lines[0];
        var editor = screen.BeginQuantity();
        editor.Text = raw;
        editor.CaretIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var layout = screen.Factory.CaptureLayout(screen.Root);
        var document = screen.Factory.Documents[screen.First.DocumentId];
        var home = document.Owner;
        screen.Factory.FloatDockable(document);
        screen.Pump();
        var floating = Assert.Single(screen.Root.Windows!);
        Assert.NotSame(home, document.Owner);
        Assert.Same(document, screen.Factory.FindDockable(floating.Layout!, item => item == document));
        Assert.Same(screen.First, document.Session);
        screen.Factory.RestoreLayout(screen.Root, layout);
        screen.Pump();
        Assert.Same(home, document.Owner);
        Assert.Same(line, screen.First.Lines[0]);
        Assert.Equal((raw, 1, true, 0), (line.Qty.RawText, line.Qty.Caret, line.Gift, line.Qty.CommitCount));
        Assert.Equal("1", screen.Second.Lines[0].QtyText);
        Assert.Equal(1m, line.Qty.Value);
        Assert.Equal(raw, screen.BeginQuantity().Text);
    }

    [AvaloniaFact]
    public void RestoredLayout_DoesNotDuplicateCommitSubscription()
    {
        using var screen = new DockScreen();
        var layout = JsonSerializer.Deserialize<WorkspaceLayout>(
            JsonSerializer.Serialize(screen.Factory.CaptureLayout(screen.Root)))!;
        screen.Factory.FloatDockable(screen.Factory.Documents[screen.First.DocumentId]);
        screen.Pump();
        screen.Factory.RestoreLayout(screen.Root, layout);
        screen.Factory.RestoreLayout(screen.Root, layout);
        screen.Pump();
        screen.BeginQuantity().Text = "8";
        screen.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        screen.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        screen.Pump();
        Assert.Equal((8m, 1), (screen.First.Lines[0].Qty.Value, screen.First.Lines[0].Qty.CommitCount));
        Assert.Equal(0, screen.Second.Lines[0].Qty.CommitCount);
    }

    [AvaloniaFact]
    public async Task ClosingDocument_CancelsLookupAndDisposesOnce()
    {
        var provider = new WaitingLookup();
        using var screen = new DockScreen(provider);
        var search = screen.First.Lookup.QueryAsync("gạo");
        var document = screen.Factory.Documents[screen.First.DocumentId];
        screen.Factory.CloseDockable(document);
        screen.Factory.CloseDockable(document);
        await search;
        Assert.Equal(1, provider.Cancellations);
        Assert.True(screen.First.IsDisposed);
        Assert.False(screen.Second.IsDisposed);
        Assert.DoesNotContain(screen.First.DocumentId, screen.Factory.Documents.Keys);
        Assert.Same(screen.Second, screen.Factory.Documents[screen.Second.DocumentId].Session);
    }

    [AvaloniaFact]
    public void Restore_ReordersTabsAndRestoresActiveAndSeparateFloatingWindow()
    {
        using var screen = new DockScreen();
        var factory = screen.Factory;
        var root = screen.Root;
        var first = factory.Documents[screen.First.DocumentId];
        var second = factory.Documents[screen.Second.DocumentId];
        var home = Assert.IsAssignableFrom<IDock>(first.Owner);
        var original = factory.CaptureLayout(root);
        factory.MoveDockable(home, second, first);
        factory.SetActiveDockable(second);
        var reversed = factory.CaptureLayout(root);
        Assert.Equal(new[] { second.Session.DocumentId, first.Session.DocumentId }, reversed.HomeTabs);
        Assert.Equal(second.Session.DocumentId, reversed.ActiveHomeTab);
        factory.FloatDockable(second);
        screen.Pump();
        var floated = factory.CaptureLayout(root);
        Assert.Equal(second.Session.DocumentId, Assert.Single(floated.FloatingDocuments));

        factory.RestoreLayout(root, original);
        screen.Pump();
        Assert.Equal(original.HomeTabs, factory.CaptureLayout(root).HomeTabs);
        Assert.Equal(original.ActiveHomeTab, factory.CaptureLayout(root).ActiveHomeTab);
        factory.RestoreLayout(root, floated);
        screen.Pump();
        Assert.Single(root.Windows!);
        Assert.Equal(floated.FloatingDocuments, factory.CaptureLayout(root).FloatingDocuments);
        factory.RestoreLayout(root, reversed);
        screen.Pump();
        Assert.Equal(reversed.HomeTabs, factory.CaptureLayout(root).HomeTabs);
        Assert.Equal(second.Session.DocumentId, factory.CaptureLayout(root).ActiveHomeTab);
        factory.CloseDockable(first);
        Assert.Throws<InvalidOperationException>(() => factory.RestoreLayout(root, original));
        Assert.Same(second, Assert.Single(home.VisibleDockables!));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoreRefusesSplitWithEmptySiblingBeforeMovingAnyDocuments(bool splitFloating)
    {
        using var screen = new DockScreen();
        var factory = screen.Factory;
        var root = screen.Root;
        var saved = factory.CaptureLayout(root);
        var first = factory.Documents[screen.First.DocumentId];
        var second = factory.Documents[screen.Second.DocumentId];
        var home = Assert.IsAssignableFrom<IDocumentDock>(first.Owner);
        factory.FloatDockable(second);
        screen.Pump();
        var floating = Assert.IsAssignableFrom<IDocumentDock>(second.Owner);
        var splitPane = splitFloating ? floating : home;
        var empty = factory.CreateDocumentDock();
        empty.IsCollapsable = false;
        factory.SplitToDock(splitPane, empty, DockOperation.Right);

        Assert.Throws<InvalidOperationException>(() => factory.RestoreLayout(root, saved));
        Assert.Throws<InvalidOperationException>(() => factory.CaptureLayout(root));
        Assert.Same(home, first.Owner);
        Assert.Same(floating, second.Owner);
        Assert.Same(splitPane.Owner, empty.Owner);
        Assert.Contains(empty, Assert.IsAssignableFrom<IDock>(splitPane.Owner).VisibleDockables!);
        Assert.Single(root.Windows!);
    }

    [AvaloniaFact]
    public void RestoreRefusesGroupedFloatingDocumentsAndInvalidSavedIds()
    {
        using var screen = new DockScreen();
        var factory = screen.Factory;
        var root = screen.Root;
        var saved = factory.CaptureLayout(root);
        var first = factory.Documents[screen.First.DocumentId];
        var second = factory.Documents[screen.Second.DocumentId];
        var home = Assert.IsAssignableFrom<IDocumentDock>(first.Owner);
        Assert.Throws<InvalidOperationException>(() =>
            factory.RestoreLayout(root, saved with { FloatingDocuments = [first.Session.DocumentId] }));
        Assert.Throws<InvalidOperationException>(() =>
            factory.RestoreLayout(root, saved with { HomeTabs = [second.Session.DocumentId, Guid.NewGuid()] }));
        Assert.Throws<InvalidOperationException>(() =>
            factory.RestoreLayout(root, saved with { ActiveHomeTab = Guid.NewGuid() }));
        Assert.Equal(saved.HomeTabs, factory.CaptureLayout(root).HomeTabs);
        factory.FloatDockable(second);
        screen.Pump();
        var floating = Assert.IsAssignableFrom<IDocumentDock>(second.Owner);
        factory.MoveDockable(home, floating, first, second);
        var groupedTabs = floating.VisibleDockables!.ToArray();

        Assert.Throws<InvalidOperationException>(() => factory.RestoreLayout(root, saved));
        Assert.Throws<InvalidOperationException>(() => factory.CaptureLayout(root));
        Assert.Same(floating, first.Owner);
        Assert.Same(floating, second.Owner);
        Assert.Equal(groupedTabs, floating.VisibleDockables);
    }

    private sealed class WaitingLookup : IProductLookup
    {
        public int Cancellations { get; private set; }

        public async Task<IReadOnlyList<ProductOption>> SearchAsync(string query, CancellationToken cancellationToken)
        {
            using var registration = cancellationToken.Register(() => Cancellations++);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return [];
        }
    }

    private sealed class DockScreen : IDisposable
    {
        public DockFactory Factory { get; } = new(session => new SalesGridView(session.Lines));
        public DocumentSession First { get; }
        public DocumentSession Second { get; } = new(Guid.NewGuid());
        public IRootDock Root { get; }
        public Window Window { get; }

        public DockScreen(IProductLookup? lookup = null)
        {
            First = new DocumentSession(Guid.NewGuid(), lookup);
            First.Lines.Add(new SalesLineVm(10, "hộp", gift: true));
            First.Lines.Add(new SalesLineVm(10, "hộp"));
            Second.Lines.Add(new SalesLineVm(10, "hộp"));
            Root = Factory.CreateWorkspace(First, Second);
            Window = new Window { Width = 1024, Height = 640, Content = new DockControl { Factory = Factory, Layout = Root } };
            Window.Show();
            Pump();
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
        }

        public TextBox BeginQuantity()
        {
            var view = Window.GetVisualDescendants().OfType<SalesGridView>().Single(v => v.IsEffectivelyVisible);
            var grid = view.Grid;
            grid.SelectedItem = First.Lines[0];
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            if (!grid.GetVisualDescendants().OfType<TextBox>().Any(tb => tb.IsEffectivelyVisible))
                Assert.True(grid.BeginEdit());
            Pump();
            var editor = grid.GetVisualDescendants().OfType<TextBox>().Single(tb => tb.IsEffectivelyVisible);
            Assert.True(editor.Focus());
            return editor;
        }

        public void Dispose()
        {
            Root.ExitWindows.Execute(null);
            Window.Close();
            First.Dispose();
            Second.Dispose();
        }
    }
}
