using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Inventory;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    [AvaloniaFact]
    public async Task InventoryShellKeepsDockInputAvailableWhileAReadIsPending()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-inventory-shell-"));
        var session = new CatalogSession();
        var late = new TaskCompletionSource<ReadPage<StockBalance>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fresh = new ReadPage<StockBalance>([InventoryBalance], 1, 25, 1);
        int requests = 0;
        var reads = new CatalogReads
        {
            ReadBalances = (_, _) => ++requests == 1 ? late.Task : Task.FromResult(fresh)
        };
        var store = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        using var connection = new ConnectionViewModel(session, reads);
        using var inventory = new InventoryViewModel(session, reads);
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, store, inventory: inventory);
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        try
        {
            await sample.DraftReady;
            var page = window.FindControl<InventoryView>("InventoryHost")!;
            var grid = page.FindControl<DataGrid>("BalanceGrid")!;
            PressShortcut(window, Key.D8, PhysicalKey.Digit8, "8");
            Assert.Equal("Tồn kho", window.ActivePageTitle);
            Assert.True(page.IsVisible);
            Assert.True(grid.IsReadOnly);
            Assert.Equal(1, requests);
            var pending = Assert.IsAssignableFrom<Task>(inventory.RefreshCommand.ExecutionTask);

            PressShortcut(window, Key.D3, PhysicalKey.Digit3, "3");
            Assert.False(page.IsVisible);
            Assert.Same(sample, window.Documents.Home.ActiveDockable);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(sample.Input.Focus());
            window.KeyTextInput("Đang soạn");
            Assert.Equal("Đang soạn", sample.Editor.Text);
            Assert.False(late.Task.IsCompleted);

            PressShortcut(window, Key.D8, PhysicalKey.Digit8, "8");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(2, requests);
            Assert.Same(InventoryBalance, Assert.Single(grid.ItemsSource!.Cast<StockBalance>()));
            late.SetResult(new([InventoryBalance with { Quantity = 999m }], 1, 25, 1));
            await pending.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            Assert.Same(InventoryBalance, Assert.Single(grid.ItemsSource!.Cast<StockBalance>()));
            Assert.Equal("Đang soạn", sample.Editor.Text);
        }
        finally
        {
            late.TrySetResult(fresh);
            await sample.Editor.SaveAsync();
            window.Close();
            await window.Startup;
        }
    }

    private static void PressShortcut(ShellWindow window, Key key, PhysicalKey physicalKey, string symbol)
    {
        window.KeyPress(key, RawInputModifiers.Control, physicalKey, symbol);
        window.KeyRelease(key, RawInputModifiers.Control, physicalKey, symbol);
    }
}
