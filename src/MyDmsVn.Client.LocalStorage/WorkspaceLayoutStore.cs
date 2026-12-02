using System.Text.Json;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Documents;

namespace MyDmsVn.Client.LocalStorage;

public sealed class WorkspaceLayoutStore(string settingsDirectory) : IWorkspaceLayoutStore
{
    private const int SchemaVersion = 1;
    private const int MaxFileBytes = 4096;
    private readonly string _path = Path.Combine(settingsDirectory, "workspace-layout.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 6,
    };

    public WorkspaceLayout? Load()
    {
        try
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
            Span<byte> bytes = stackalloc byte[MaxFileBytes + 1];
            var length = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            if (length > MaxFileBytes)
                return null;

            var file = JsonSerializer.Deserialize<LayoutFile>(bytes[..length], JsonOptions);
            if (file is null || file.Version != SchemaVersion)
                return null;

            var layout = new WorkspaceLayout(file.Tabs, file.ActiveTab, file.Window, file.FloatingTabs);
            return IsValid(layout) ? layout : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public bool Save(WorkspaceLayout layout)
    {
        if (layout.Tabs is not { Length: >= 2 and <= 4 } || layout.FloatingTabs is { Length: > 2 })
            return false;

        var snapshot = layout with
        {
            Tabs = layout.Tabs.ToArray(),
            FloatingTabs = layout.FloatingTabs?.ToArray(),
        };
        if (!IsValid(snapshot))
            return false;

        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(settingsDirectory);
            var candidate = Path.Combine(settingsDirectory, $"workspace-layout.{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryPath = candidate;
                JsonSerializer.Serialize(stream, new LayoutFile(SchemaVersion, snapshot.Tabs,
                    snapshot.ActiveTab, snapshot.Window, snapshot.FloatingTabs), JsonOptions);
            }
            // Readers see one complete snapshot even if two instances exit together.
            File.Move(temporaryPath, _path, overwrite: true);
            temporaryPath = null;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static bool IsValid(WorkspaceLayout layout)
    {
        var tabs = layout.Tabs.ToHashSet(StringComparer.Ordinal);
        if (tabs.Count != layout.Tabs.Length || !tabs.Contains("workspace") || !tabs.Contains("settings") ||
            tabs.Any(tab => tab is not ("workspace" or "settings" or "sample-a" or "sample-b")) ||
            !tabs.Contains(layout.ActiveTab))
            return false;

        if (layout.Window is { Width: <= 0 } or { Height: <= 0 })
            return false;

        return layout.FloatingTabs is not { } floating ||
            !floating.Contains(layout.ActiveTab, StringComparer.Ordinal) &&
            floating.Distinct(StringComparer.Ordinal).Count() == floating.Length &&
            floating.All(tab => tab is ("sample-a" or "sample-b") && tabs.Contains(tab));
    }

    private sealed record LayoutFile(
        int Version,
        string[] Tabs,
        string ActiveTab,
        WorkspaceBounds? Window = null,
        string[]? FloatingTabs = null);
}
