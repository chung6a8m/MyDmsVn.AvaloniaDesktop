using System.Text.Json;
using Avalonia.Controls;
using System.Reflection;
using System.Security.Cryptography;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
    public void RequestsObserveNestedGridAndLiveSelectionWithoutChangingTheEditor()
    {
        WithSnapshotWindow((window, directory) =>
        {
            JsonElement Request(string label) => ReadSnapshot(window, directory, label);
            void Pump() => PumpWindow(window);

            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var rows = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            var idle = Request("idle");
            var idleMetrics = FirstGrid(idle).GetProperty("metrics");
            Assert.Equal("Nested", idleMetrics.GetProperty("effectiveBackend").GetString());
            Assert.True(idleMetrics.GetProperty("displayedRowControls").GetInt32() > 0);
            Assert.True(idleMetrics.GetProperty("visualCells").GetInt32() > 0);
            Assert.True(idleMetrics.GetProperty("populatedCells").GetInt32() > 0);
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
    public void InlineSnapshotsKeepTheEditorAndDistinguishPendingQueryFromCommittedProduct()
    {
        WithSnapshotWindow((window, directory) =>
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible);
            var grid = view.Grid;
            var row = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource)[0];
            var original = (row.LineId, row.ProductId, Qty: row.Qty.Value, Price: row.UnitPrice.Value, row.Gift);
            grid.SelectedItem = row;
            grid.CurrentColumn = grid.Columns[0];
            grid.Focus();
            Assert.True(grid.BeginEdit());
            PumpWindow(window);
            var editor = Assert.Single(grid.GetVisualDescendants().OfType<ProductLookupTextBox>(), b => b.IsEffectivelyVisible);
            editor.SelectAll();
            window.KeyTextInput("TR-03");
            Assert.True(SpinWait.SpinUntil(() =>
            {
                PumpWindow(window);
                return view.ActiveProductEdit is { IsLoading: false, IsPopupOpen: true };
            }, TimeSpan.FromSeconds(3)));

            var pending = ReadSnapshot(window, directory, "inline-pending");
            var state = FirstGrid(pending);
            var lookup = state.GetProperty("inlineLookup");
            Assert.Equal(row.LineId, lookup.GetProperty("lineId").GetGuid());
            Assert.Equal("TR-03", lookup.GetProperty("pendingText").GetString());
            Assert.Contains(lookup.GetProperty("items").EnumerateArray(), option => option.GetProperty("productId").GetInt32() == 319);
            Assert.Equal(JsonValueKind.Null, lookup.GetProperty("candidate").ValueKind);
            Assert.Equal(original.ProductId, state.GetProperty("selectedLine").GetProperty("productId").GetInt32());
            Assert.Equal("TR-03", state.GetProperty("editor").GetProperty("text").GetString());
            Assert.True(state.GetProperty("editor").GetProperty("focused").GetBoolean());

            var second = ReadSnapshot(window, directory, "inline-pending-again");
            Assert.Equal(state.GetProperty("editor").GetProperty("objectId").GetInt32(),
                FirstGrid(second).GetProperty("editor").GetProperty("objectId").GetInt32());
            Assert.Same(editor, window.FocusManager!.GetFocusedElement());
            Assert.Equal(original, (row.LineId, row.ProductId, row.Qty.Value, row.UnitPrice.Value, row.Gift));
            var client = typeof(App).Assembly;
            Assert.Equal(client.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
                second.GetProperty("clientAssembly").GetProperty("informationalVersion").GetString());
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(client.Location))),
                second.GetProperty("clientAssembly").GetProperty("sha256").GetString());

            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            PumpWindow(window);
            var committed = FirstGrid(ReadSnapshot(window, directory, "inline-committed"));
            Assert.Equal(JsonValueKind.Null, committed.GetProperty("inlineLookup").ValueKind);
            var selected = committed.GetProperty("selectedLine");
            Assert.Equal(original.LineId, selected.GetProperty("lineId").GetGuid());
            Assert.Equal(319, selected.GetProperty("productId").GetInt32());
            Assert.Equal(("TR-03", "Trà xanh", "Túi"), (selected.GetProperty("productCode").GetString(),
                selected.GetProperty("productName").GetString(), selected.GetProperty("unit").GetString()));
            Assert.Equal((original.Qty, original.Price, original.Gift), (row.Qty.Value, row.UnitPrice.Value, row.Gift));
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
        }, variable: "AD00C_SNAPSHOT_DIR");
    }

    private static void WithSnapshotWindow(Action<MainWindow, string> test, string variable = "AD00D_SNAPSHOT_DIR")
    {
        string directory = Directory.CreateTempSubdirectory("ad00d-snap-").FullName;
        string alternate = variable == "AD00D_SNAPSHOT_DIR" ? "AD00C_SNAPSHOT_DIR" : "AD00D_SNAPSHOT_DIR";
        string? previous = Environment.GetEnvironmentVariable(variable);
        string? previousAlternate = Environment.GetEnvironmentVariable(alternate);
        MainWindow? window = null;
        try
        {
            Environment.SetEnvironmentVariable(alternate, null);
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
            Environment.SetEnvironmentVariable(alternate, previousAlternate);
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
        var bytes = File.ReadAllBytes(response);
        Assert.Equal((byte)'\n', bytes[^1]);
        Assert.DoesNotContain((byte)'\r', bytes);
        using var json = JsonDocument.Parse(bytes);
        return json.RootElement.Clone();
    }

    private static JsonElement FirstGrid(JsonElement snapshot) => snapshot.GetProperty("windows")[0].GetProperty("grids")[0];
}
