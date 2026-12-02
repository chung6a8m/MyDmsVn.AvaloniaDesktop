using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.AvaloniaDesktop.Tests;
using MyDmsVn.Client.Platform;

[assembly: AvaloniaTestApplication(typeof(HeadlessAppBuilder))]

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class ShellTests
{
    [AvaloniaFact]
    public async Task ShortcutChangesVisibleDockPageAndSettingsCanSelectTheme()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-shell-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var session = runtime.OpenShell();
        var window = session.Window;
        window.Show();
        try
        {
            Assert.Equal("Không gian làm việc", window.ActivePageTitle);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.True(window.HasActiveDockPage, string.Join(", ", window.GetVisualDescendants().Select(x => x.GetType().Name)));
            window.KeyPress(Key.D2, RawInputModifiers.Control, PhysicalKey.Digit2, "2");
            window.KeyRelease(Key.D2, RawInputModifiers.Control, PhysicalKey.Digit2, "2");
            Assert.Equal("Cài đặt", window.ActivePageTitle);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.True(window.HasActiveDockPage, string.Join(", ", window.GetVisualDescendants().Select(x => x.GetType().Name)));
            var theme = window.FindControl<ComboBox>("ThemePicker")!;
            theme.SelectedIndex = 2;
            Assert.Equal(ThemeVariant.Dark, window.RequestedThemeVariant);
            theme.SelectedIndex = 1;
            Assert.Equal(ThemeVariant.Light, window.RequestedThemeVariant);
            theme.SelectedIndex = 0;
            Assert.Equal(ThemeVariant.Default, window.RequestedThemeVariant);
            window.KeyPress(Key.D1, RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            Assert.Equal("Không gian làm việc", window.ActivePageTitle);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Assert.True(window.HasActiveDockPage, string.Join(", ", window.GetVisualDescendants().Select(x => x.GetType().Name)));
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
        Assert.True(session.Lifetime.Stopping.IsCancellationRequested);
    }

    [AvaloniaFact]
    public async Task ProductCatalogShortcutOpensBoundPageAndReturnsToWorkspace()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-shell-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var session = runtime.OpenShell();
        var window = session.Window;
        window.Show();
        try
        {
            window.KeyPress(Key.D6, RawInputModifiers.Control, PhysicalKey.Digit6, "6");
            window.KeyRelease(Key.D6, RawInputModifiers.Control, PhysicalKey.Digit6, "6");
            Assert.Equal("Sản phẩm", window.ActivePageTitle);
            var catalog = window.FindControl<UserControl>("ProductsHost");
            Assert.NotNull(catalog);
            Assert.True(catalog.IsVisible);
            Assert.NotNull(catalog.DataContext);

            window.KeyPress(Key.D1, RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            window.KeyRelease(Key.D1, RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            Assert.False(catalog.IsVisible);
            Assert.Equal("Không gian làm việc", window.ActivePageTitle);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task ClosingWindowCancelsWorkAndDropsLateCompletion()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-shell-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var session = runtime.OpenShell();
        using var another = runtime.OpenShell();
        Assert.NotSame(session.Lifetime, another.Lifetime);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var applied = false;
        var window = session.Window;
        window.Show();
        try
        {
            var operation = session.Lifetime.RunAsync(_ => pending.Task, () => applied = true);
            window.Close();
            Assert.True(session.Lifetime.Stopping.IsCancellationRequested);
            Assert.False(another.Lifetime.Stopping.IsCancellationRequested);
            pending.SetResult();
            await operation;
            Assert.False(applied);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task OperationFailureRecordsOnlySafeCode()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-shell-"));
        using var runtime = new RuntimeComposition(folder.Paths);
        using var session = runtime.OpenShell();
        const string secret = "password=pretend-secret";
        var applied = false;
        await session.Lifetime.RunAsync(_ => Task.FromException(new InvalidOperationException(secret)), () => applied = true);
        Assert.False(applied);
        var log = Assert.Single(Directory.GetFiles(folder.Paths.LogDirectory));
        var text = File.ReadAllText(log);
        Assert.Contains("unhandled", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, text);
    }
}

internal sealed class TestDirectory(DirectoryInfo directory) : IDisposable
{
    public AppPaths Paths { get; } = new(
        Path.Combine(directory.FullName, "settings"),
        Path.Combine(directory.FullName, "drafts"),
        Path.Combine(directory.FullName, "logs"));

    public void Dispose() => directory.Delete(recursive: true);
}
