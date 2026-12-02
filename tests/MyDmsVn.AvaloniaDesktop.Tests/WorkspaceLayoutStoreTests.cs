using System.Text.Json.Nodes;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.LocalStorage;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class WorkspaceLayoutStoreTests
{
    private static WorkspaceLayout SampleLayout() => new(
        ["workspace", "sample-b", "settings", "sample-a"], "sample-b",
        new WorkspaceBounds(-330, 72, 990, 640, true), ["sample-a"]);

    [Fact]
    public void RecreatingStoreRestoresOnlyLayoutMetadata()
    {
        using var directory = NewDirectory();
        var path = LayoutPath(directory);
        var expected = SampleLayout();
        Assert.True(new WorkspaceLayoutStore(directory.Paths.SettingsDirectory).Save(expected));

        var restored = Assert.IsType<WorkspaceLayout>(new WorkspaceLayoutStore(directory.Paths.SettingsDirectory).Load());
        Assert.Equal(expected.Tabs, restored.Tabs);
        Assert.Equal(expected.ActiveTab, restored.ActiveTab);
        Assert.Equal(expected.Window, restored.Window);
        Assert.Equal(expected.FloatingTabs, restored.FloatingTabs);

        var json = Assert.IsType<JsonObject>(JsonNode.Parse(File.ReadAllText(path)));
        Assert.Equal(1, json["version"]!.GetValue<int>());
        Assert.Equal(new[] { "activeTab", "floatingTabs", "tabs", "version", "window" },
            json.Select(property => property.Key).Order(StringComparer.Ordinal));
        var window = Assert.IsType<JsonObject>(json["window"]);
        Assert.Equal(new[] { "height", "maximized", "width", "x", "y" },
            window.Select(property => property.Key).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"version":2,"tabs":["workspace","settings"],"activeTab":"workspace"}""")]
    [InlineData("""{"version":1,"tabs":["workspace","settings"],"activeTab":"workspace","accessToken":"fixture"}""")]
    [InlineData("""{"version":1,"version":1,"tabs":["workspace","settings"],"activeTab":"workspace"}""")]
    [InlineData("""{"version":1,"tabs":["workspace","settings","unknown"],"activeTab":"workspace"}""")]
    [InlineData("""{"version":1,"tabs":["workspace","settings"],"activeTab":"sample-a"}""")]
    [InlineData("""{"version":1,"tabs":["workspace","settings"],"activeTab":"workspace","window":{"x":0,"y":0,"width":1000,"height":750,"maximized":false,"payload":"fixture"}}""")]
    public void InvalidLayoutFallsBackWithoutTouchingOtherFiles(string invalidLayout)
    {
        using var directory = NewDirectory();
        Directory.CreateDirectory(directory.Paths.SettingsDirectory);
        Directory.CreateDirectory(directory.Paths.DraftDirectory);
        var draft = Path.Combine(directory.Paths.DraftDirectory, "draft.fixture");
        var pending = Path.Combine(directory.Paths.DraftDirectory, "pending.fixture");
        var layout = LayoutPath(directory);
        File.WriteAllText(draft, "draft sentinel");
        File.WriteAllText(pending, "pending sentinel");
        File.WriteAllText(layout, invalidLayout);

        var store = new WorkspaceLayoutStore(directory.Paths.SettingsDirectory);
        Assert.Null(store.Load());
        Assert.Equal(invalidLayout, File.ReadAllText(layout));

        Assert.True(store.Save(SampleLayout()));
        Assert.Equal("draft sentinel", File.ReadAllText(draft));
        Assert.Equal("pending sentinel", File.ReadAllText(pending));
    }

    [Fact]
    public void OversizedLayoutIsRejectedEvenWithAValidJsonPrefix()
    {
        using var directory = NewDirectory();
        var store = new WorkspaceLayoutStore(directory.Paths.SettingsDirectory);
        Assert.True(store.Save(SampleLayout()));
        File.AppendAllText(LayoutPath(directory), new string(' ', 4096));

        Assert.Null(store.Load());
    }

    [Fact]
    public void InvalidSnapshotCannotOverwriteTheLastUsableLayout()
    {
        using var directory = NewDirectory();
        var store = new WorkspaceLayoutStore(directory.Paths.SettingsDirectory);
        var layout = SampleLayout();
        Assert.True(store.Save(layout));
        var previous = File.ReadAllBytes(LayoutPath(directory));

        WorkspaceLayout[] invalidSnapshots =
        [
            layout with { Tabs = ["workspace", "settings", "sample-b", "sample-b"] },
            layout with { Tabs = ["workspace", "sample-b"] },
            layout with { FloatingTabs = ["settings"] },
            layout with { ActiveTab = "sample-a", FloatingTabs = ["sample-a"] },
            layout with { FloatingTabs = ["sample-a", "sample-a"] },
            layout with { Window = new WorkspaceBounds(0, 0, 0, 640, false) },
        ];
        foreach (var invalid in invalidSnapshots)
            Assert.False(store.Save(invalid));

        Assert.Equal(previous, File.ReadAllBytes(LayoutPath(directory)));
        Assert.Single(Directory.EnumerateFileSystemEntries(directory.Paths.SettingsDirectory));
    }

    [Fact]
    public void UnwritableOrUnreadableLocationsDoNotEscapeTheStore()
    {
        using var directory = NewDirectory();
        File.WriteAllText(directory.Paths.SettingsDirectory, "existing user file");
        var blockedSettings = new WorkspaceLayoutStore(directory.Paths.SettingsDirectory);
        Assert.Null(blockedSettings.Load());
        Assert.False(blockedSettings.Save(SampleLayout()));
        Assert.Equal("existing user file", File.ReadAllText(directory.Paths.SettingsDirectory));
        File.Delete(directory.Paths.SettingsDirectory);

        var path = LayoutPath(directory);
        Directory.CreateDirectory(path);
        var store = new WorkspaceLayoutStore(directory.Paths.SettingsDirectory);
        Assert.Null(store.Load());
        Assert.False(store.Save(SampleLayout()));
        Assert.Equal(path, Assert.Single(Directory.EnumerateFileSystemEntries(directory.Paths.SettingsDirectory)));
    }

    private static TestDirectory NewDirectory() => new(Directory.CreateTempSubdirectory("mydmsvn-layout-"));

    private static string LayoutPath(TestDirectory directory) =>
        Path.Combine(directory.Paths.SettingsDirectory, "workspace-layout.json");
}
