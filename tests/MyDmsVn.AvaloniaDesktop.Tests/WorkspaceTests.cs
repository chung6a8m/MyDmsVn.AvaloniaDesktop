using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.LocalStorage;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class WorkspaceTests
{
    [AvaloniaFact]
    public async Task ReopenReusesEditorAndDiscardFencesLateCompletion()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-workspace-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var shell = runtime.OpenShell();
        var window = shell.Window;
        window.Show();
        var workspace = window.Documents;
        var first = workspace.OpenSample("sample-a");
        first.Editor.Text = "đang nhập";
        var second = workspace.OpenSample("sample-b");
        Assert.NotSame(first.Editor, second.Editor);
        Assert.Empty(second.Editor.Text);
        Assert.Same(first, workspace.OpenSample("sample-a"));
        Assert.Same(first, workspace.Home.ActiveDockable);

        var finished = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var applied = false;
        var operation = first.Editor.RunAsync(_ => finished.Task, _ => applied = true);
        workspace.Factory.CloseDockable(first);
        Respond(window, "KeepEditing");
        Assert.Equal("đang nhập", first.Editor.Text);
        Assert.False(first.Editor.IsDisposed);
        Assert.Same(first.Input, window.FocusManager!.GetFocusedElement());

        workspace.Factory.CloseDockable(first);
        Respond(window, "DiscardEdits");
        Assert.True(first.Editor.IsDisposed);
        Assert.True(first.Editor.Stopping.IsCancellationRequested);
        first.Editor.Text = "Ignored";
        Assert.Equal("đang nhập", first.Editor.Text);
        await operation.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(finished.Task.IsCompleted);
        finished.SetResult("Late");
        Dispatcher.UIThread.RunJobs();
        Assert.False(applied);
        Assert.NotSame(first, workspace.OpenSample("sample-a"));
        Assert.False(second.Editor.IsDisposed);
        window.Close();
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task AppCancelKeepsAllEditorsAndConfirmedExitRestoresOnlyLayout()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-workspace-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var shell = runtime.OpenShell();
        var window = shell.Window;
        window.Show();
        var first = window.Documents.OpenSample("sample-a");
        var second = window.Documents.OpenSample("sample-b");
        first.Editor.Text = "private sample A";
        second.Editor.Text = "private sample B";
        window.Close();
        Respond(window, "KeepEditing");
        Assert.True(window.IsVisible);
        Assert.False(first.Editor.IsDisposed);
        Assert.False(second.Editor.IsDisposed);
        Assert.Equal("private sample A", first.Editor.Text);
        Assert.Equal("private sample B", second.Editor.Text);
        window.Close();
        Respond(window, "DiscardEdits");
        Assert.False(window.IsVisible);
        Assert.True(first.Editor.IsDisposed);
        Assert.True(second.Editor.IsDisposed);
        await window.Startup;

        for (var i = 0; i < 2; i++)
        {
            using var reopened = runtime.OpenShell();
            reopened.Window.Show();
            var documents = reopened.Window.Documents;
            Assert.Equal(new[] { "workspace", "settings", "sample-a", "sample-b" },
                documents.Home.VisibleDockables!.Select(x => x.Id));
            var restored = Assert.IsType<SampleDocument>(documents.Home.ActiveDockable);
            Assert.Equal("sample-b", restored.Id);
            Assert.Empty(restored.Editor.Text);
            Assert.Same(restored, documents.OpenSample("sample-b"));
            reopened.Window.Close();
            await reopened.Window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task FloatAndRedockKeepSameEditorAndClosingFloatingWindowReturnsToTabs()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-workspace-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var shell = runtime.OpenShell();
        var window = shell.Window;
        window.Show();
        var workspace = window.Documents;
        var sample = workspace.OpenSample("sample-a");
        sample.Editor.Text = "chưa lưu";
        workspace.ToggleFloating(sample);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(workspace.Home, sample.Owner);
        var host = Assert.IsAssignableFrom<Window>(Assert.Single(workspace.Root.Windows!).Host);
        Assert.Same(sample, workspace.OpenSample("sample-a"));
        host.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(workspace.Home, sample.Owner);
        Assert.Same(sample, workspace.Home.ActiveDockable);
        Assert.Equal("chưa lưu", sample.Editor.Text);
        Assert.False(sample.Editor.IsDisposed);
        window.Close();
        Respond(window, "DiscardEdits");
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task KeyboardNavigationAndRestartRestoreOrderedHomeTabsAndFloatingDocument()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-workspace-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var shell = runtime.OpenShell();
        var window = shell.Window;
        window.Show();
        var workspace = window.Documents;
        window.KeyPress(Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, "3");
        var first = Assert.IsType<SampleDocument>(workspace.Home.ActiveDockable);
        window.KeyPress(Key.D4, RawInputModifiers.Control, PhysicalKey.Digit4, "4");
        var second = Assert.IsType<SampleDocument>(workspace.Home.ActiveDockable);
        second.Editor.Text = "discard even while floating";
        workspace.ToggleFloating(second);
        Dispatcher.UIThread.RunJobs();
        var oldHost = Assert.IsAssignableFrom<Window>(Assert.Single(workspace.Root.Windows!).Host);
        workspace.OpenSample("sample-a");
        window.KeyPress(Key.PageUp, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.PageUp, null);
        Assert.Equal(new[] { "workspace", "sample-a", "settings" }, workspace.Home.VisibleDockables!.Select(tab => tab.Id));

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(oldHost.IsEnabled);
        Respond(window, "KeepEditing");
        Assert.True(oldHost.IsEnabled);
        Assert.False(second.Editor.IsDisposed);
        window.Close();
        Respond(window, "DiscardEdits");
        Assert.True(second.Editor.IsDisposed);
        Assert.False(oldHost.IsVisible);
        await window.Startup;

        using var reopened = runtime.OpenShell();
        reopened.Window.Show();
        var restored = reopened.Window.Documents;
        Assert.Equal(new[] { "workspace", "sample-a", "settings" }, restored.Home.VisibleDockables!.Select(tab => tab.Id));
        Assert.Equal(first.Id, restored.Home.ActiveDockable!.Id);
        var newHost = Assert.IsAssignableFrom<Window>(Assert.Single(restored.Root.Windows!).Host);
        var floating = restored.OpenSample("sample-b");
        Assert.NotSame(second, floating);
        Assert.Empty(floating.Editor.Text);
        Assert.NotSame(restored.Home, floating.Owner);
        newHost.KeyPress(Key.W, RawInputModifiers.Control, PhysicalKey.W, "w");
        Dispatcher.UIThread.RunJobs();
        Assert.True(floating.Editor.IsDisposed);
        Assert.False(newHost.IsVisible);
        reopened.Window.Close();
        await reopened.Window.Startup;
    }

    [AvaloniaFact]
    public async Task RestoringTinyBoundsKeepsTheShellUsable()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-workspace-"));
        var store = new WorkspaceLayoutStore(folder.Paths.SettingsDirectory);
        Assert.True(store.Save(new WorkspaceLayout(["workspace", "settings"], "workspace",
            new WorkspaceBounds(0, 0, 1, 1, false))));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var shell = runtime.OpenShell();
        var window = shell.Window;
        window.Show();
        try
        {
            Assert.True(window.Width >= 620);
            Assert.True(window.Height >= 420);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    private static void Respond(Window owner, string button)
    {
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(owner.OwnedWindows);
        dialog.GetVisualDescendants().OfType<Button>().Single(x => x.Name == button)
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
}
