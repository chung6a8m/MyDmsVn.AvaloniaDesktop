using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Tests;

[CollectionDefinition("Interactive snapshot environment", DisableParallelization = true)]
public class InteractiveSnapshotCollection;

[Collection("Interactive snapshot environment")]
public sealed class InteractiveSnapshotTests
{
    [AvaloniaFact]
    public void RequestsObserveRowlessGridAndLiveSelectionWithoutChangingTheEditor()
    {
        WithSnapshotWindow((window, directory) =>
        {
            JsonElement Request(string label) => ReadSnapshot(window, directory, label);
            void Pump() => PumpWindow(window);

            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var rows = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            var idle = Request("idle");
            var idleMetrics = FirstGrid(idle).GetProperty("metrics");
            Assert.True(idleMetrics.GetProperty("rowless").GetBoolean());
            Assert.Equal(0, idleMetrics.GetProperty("ownedCells").GetInt32());
            Assert.Equal(0, idleMetrics.GetProperty("visualCells").GetInt32());
            Assert.Equal(JsonValueKind.Null, idle.GetProperty("interval").ValueKind);

            var initialTheme = idle.GetProperty("windows")[0].GetProperty("theme").GetString();
            var toggle = Assert.IsType<Button>(window.FindControl<Button>("ToggleTheme"));
            toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var changed = Request("changed-theme").GetProperty("windows")[0].GetProperty("theme").GetString();
            Assert.Equal(initialTheme == "Light" ? "Dark" : "Light", changed);

            grid.SelectedItem = rows[0];
            grid.CurrentColumn = grid.Columns[2];
            grid.Focus();
            Assert.True(grid.BeginEdit());
            Pump();
            var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), b => b.IsEffectivelyVisible);
            editor.SelectAll();
            window.KeyTextInput("12");
            Pump();
            editor.SelectionStart = 0;
            editor.SelectionEnd = 1;
            var active = Request("selection");
            var activeGrid = FirstGrid(active);
            var state = activeGrid.GetProperty("editor");
            Assert.True(state.GetProperty("focused").GetBoolean());
            Assert.Equal(("12", 0, 1), (state.GetProperty("text").GetString(),
                state.GetProperty("selectionStart").GetInt32(), state.GetProperty("selectionEnd").GetInt32()));
            var selected = activeGrid.GetProperty("selectedLine");
            Assert.Equal(rows[0].LineId, selected.GetProperty("lineId").GetGuid());
            Assert.Equal(0, selected.GetProperty("qty").GetProperty("commitCount").GetInt32());

            var again = Request("same-editor");
            Assert.Equal(state.GetProperty("objectId").GetInt32(),
                FirstGrid(again).GetProperty("editor").GetProperty("objectId").GetInt32());
            Assert.Same(editor, window.FocusManager!.GetFocusedElement());
            Assert.Equal((0, 1, 0), (editor.SelectionStart, editor.SelectionEnd, rows[0].Qty.CommitCount));

            var otherEditor = new TextBox();
            var otherWindow = new Window { Content = otherEditor };
            try
            {
                otherWindow.Show();
                Assert.True(otherEditor.Focus());
                var outside = Request("other-window-focused");
                Assert.Equal(JsonValueKind.Null, outside.GetProperty("windows")[0].GetProperty("focusType").ValueKind);
            }
            finally
            {
                otherWindow.Close();
            }

            // An existing directory at the output path makes the atomic publication fail.
            Directory.CreateDirectory(Path.Combine(directory, "blocked.json"));
            File.WriteAllText(Path.Combine(directory, "blocked.request"), "");
            Assert.True(SpinWait.SpinUntil(() =>
            {
                Pump();
                return File.Exists(Path.Combine(directory, "blocked.json.tmp"));
            }, TimeSpan.FromSeconds(3)));
            var afterFailure = Request("after-failed-publication");
            Assert.Equal(JsonValueKind.Null, afterFailure.GetProperty("interval").ValueKind);
        });
    }

    [AvaloniaFact]
    public void RedockingBesideAnotherDocumentKeepsBothGridsInTheSnapshot()
    {
        WithSnapshotWindow((window, directory) =>
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var root = Assert.IsAssignableFrom<IRootDock>(host.Layout);
            var home = Assert.IsAssignableFrom<IDocumentDock>(Assert.Single(root.VisibleDockables!));
            var first = Assert.IsType<SessionDocument>(home.VisibleDockables![0]);
            var second = Assert.IsType<SessionDocument>(home.VisibleDockables[1]);
            var expectedIds = new[] { first.Session.DocumentId, second.Session.DocumentId };

            var homeSnapshot = ReadSnapshot(window, directory, "before-float");
            Assert.Equal(expectedIds, homeSnapshot.GetProperty("layout").GetProperty("homeTabs")
                .EnumerateArray().Select(tab => tab.GetGuid()));

            var factory = Assert.IsType<DockFactory>(host.Factory);
            factory.FloatDockable(second);
            PumpWindow(window);
            Assert.Single(root.Windows!);
            Assert.True(host.DockManager!.ValidateDockable(second, home, DragAction.Move, DockOperation.Right, true));
            PumpWindow(window);
            var visibleGrids = window.GetVisualDescendants().OfType<SalesGridView>()
                .Where(view => view.IsEffectivelyVisible).Select(view => view.Grid).ToArray();
            Assert.Equal(2, visibleGrids.Length);
            var secondaryGrid = Assert.Single(visibleGrids, grid => ReferenceEquals(grid.ItemsSource, second.Session.Lines));
            var line = second.Session.Lines[0];
            secondaryGrid.SelectedItem = line;
            secondaryGrid.CurrentColumn = secondaryGrid.Columns[2];
            secondaryGrid.Focus();
            Assert.True(secondaryGrid.BeginEdit());
            PumpWindow(window);

            var captureError = Assert.Throws<InvalidOperationException>(() => factory.CaptureLayout(root));
            var snapshot = ReadSnapshot(window, directory, "after-redock");
            Assert.False(snapshot.TryGetProperty("error", out var error), error.ToString());
            Assert.Equal(JsonValueKind.Null, snapshot.GetProperty("layout").ValueKind);
            Assert.Equal(captureError.Message, snapshot.GetProperty("layoutError").GetString());
            var documents = snapshot.GetProperty("documents").EnumerateArray().ToArray();
            Assert.Equal(expectedIds, documents.Select(doc => doc.GetProperty("documentId").GetGuid()));
            var hostWindow = Assert.Single(snapshot.GetProperty("windows").EnumerateArray());
            var grids = hostWindow.GetProperty("grids").EnumerateArray().ToDictionary(grid => grid.GetProperty("documentId").GetGuid());
            Assert.Equal(documents.Length, grids.Count);
            var secondary = grids[second.Session.DocumentId];
            Assert.Equal(line.LineId, secondary.GetProperty("selectedLine").GetProperty("lineId").GetGuid());
            var editor = secondary.GetProperty("editor");
            Assert.Equal(line.LineId, editor.GetProperty("line").GetProperty("lineId").GetGuid());
            Assert.Equal(line.QtyText, editor.GetProperty("text").GetString());
            Assert.True(editor.GetProperty("focused").GetBoolean());
            foreach (var doc in documents)
            {
                var metrics = grids[doc.GetProperty("documentId").GetGuid()].GetProperty("metrics");
                Assert.Equal(doc.GetProperty("count").GetInt32(), metrics.GetProperty("totalRows").GetInt32());
                Assert.True(metrics.GetProperty("logicalRows").GetInt32() > 0);
            }
            Assert.Equal("before-float", snapshot.GetProperty("interval").GetProperty("previousRequest").GetString());
            Assert.Equal(JsonValueKind.Null, homeSnapshot.GetProperty("layoutError").ValueKind);
        });
    }

    private static void WithSnapshotWindow(Action<MainWindow, string> test)
    {
        string directory = Directory.CreateTempSubdirectory("ad00c-snap-").FullName;
        const string variable = "AD00C_SNAPSHOT_DIR";
        string? previous = Environment.GetEnvironmentVariable(variable);
        MainWindow? window = null;
        try
        {
            Environment.SetEnvironmentVariable(variable, directory);
            window = new MainWindow();
            window.Show();
            PumpWindow(window);
            test(window, directory);
        }
        finally
        {
            window?.Close();
            Environment.SetEnvironmentVariable(variable, previous);
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void PumpWindow(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
    }

    private static JsonElement ReadSnapshot(Window window, string directory, string label)
    {
        File.WriteAllText(Path.Combine(directory, label + ".request"), "");
        string response = Path.Combine(directory, label + ".json");
        Assert.True(SpinWait.SpinUntil(() => { PumpWindow(window); return File.Exists(response); }, TimeSpan.FromSeconds(3)),
            $"No response for snapshot {label}.");
        using var json = JsonDocument.Parse(File.ReadAllText(response));
        return json.RootElement.Clone();
    }

    private static JsonElement FirstGrid(JsonElement snapshot) => snapshot.GetProperty("windows")[0].GetProperty("grids")[0];
}
