namespace MyDmsVn.Client.Core.Documents;

public sealed record WorkspaceBounds(int X, int Y, int Width, int Height, bool Maximized);

public sealed record WorkspaceLayout(
    string[] Tabs,
    string ActiveTab,
    WorkspaceBounds? Window,
    string[]? FloatingTabs = null);

public interface IWorkspaceLayoutStore
{
    WorkspaceLayout? Load();
    bool Save(WorkspaceLayout layout);
}
