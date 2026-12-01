using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;

namespace GridLookupDock.Spike.Tests;

[CollectionDefinition("Interactive snapshot environment", DisableParallelization = true)]
public class InteractiveSnapshotCollection;

[Collection("Interactive snapshot environment")]
public sealed class InteractiveSnapshotTests
{
    [AvaloniaFact]
    public void RequestsObserveRowlessGridAndLiveSelectionWithoutChangingTheEditor()
    {
        string directory = Directory.CreateTempSubdirectory("ad00c-snap-").FullName;
        const string variable = "AD00C_SNAPSHOT_DIR";
        string? previous = Environment.GetEnvironmentVariable(variable);
        MainWindow? window = null;
        Window? otherWindow = null;
        try
        {
            Environment.SetEnvironmentVariable(variable, directory);
            window = new MainWindow();
            window.Show();
            Pump();
            var grid = Assert.Single(window.GetVisualDescendants().OfType<SalesGridView>(), v => v.IsEffectivelyVisible).Grid;
            var rows = Assert.IsAssignableFrom<IReadOnlyList<SalesLineVm>>(grid.ItemsSource);
            var idle = Request("idle");
            var idleMetrics = FirstGrid(idle).GetProperty("metrics");
            Assert.True(idleMetrics.GetProperty("rowless").GetBoolean());
            Assert.Equal(0, idleMetrics.GetProperty("ownedCells").GetInt32());
            Assert.Equal(0, idleMetrics.GetProperty("visualCells").GetInt32());
            Assert.Equal(JsonValueKind.Null, idle.GetProperty("interval").ValueKind);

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
            otherWindow = new Window { Content = otherEditor };
            otherWindow.Show();
            Assert.True(otherEditor.Focus());
            var outside = Request("other-window-focused");
            Assert.Equal(JsonValueKind.Null, outside.GetProperty("windows")[0].GetProperty("focusType").ValueKind);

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
        }
        finally
        {
            otherWindow?.Close();
            window?.Close();
            Environment.SetEnvironmentVariable(variable, previous);
            Directory.Delete(directory, recursive: true);
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window!.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }

        JsonElement Request(string label)
        {
            File.WriteAllText(Path.Combine(directory, label + ".request"), "");
            string response = Path.Combine(directory, label + ".json");
            Assert.True(SpinWait.SpinUntil(() => { Pump(); return File.Exists(response); }, TimeSpan.FromSeconds(3)),
                $"No response for snapshot {label}.");
            using var json = JsonDocument.Parse(File.ReadAllText(response));
            return json.RootElement.Clone();
        }

        static JsonElement FirstGrid(JsonElement snapshot) => snapshot.GetProperty("windows")[0].GetProperty("grids")[0];
    }
}
