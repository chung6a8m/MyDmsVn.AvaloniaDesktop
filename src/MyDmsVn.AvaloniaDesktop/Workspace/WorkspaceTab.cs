using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Dock.Model.Mvvm.Controls;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal class WorkspaceTab : Document, IRecyclingDataTemplate
{
    public WorkspaceTab(string id, string title)
    {
        Id = id;
        Title = title;
        CanClose = false;
        CanFloat = false;
        CanDrag = false;
        CanDrop = false;
        ContentPanel = new StackPanel
        {
            Margin = new Thickness(22),
            Spacing = 12,
            Children = { new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeight.SemiBold } },
        };
        View = new ScrollViewer { Content = ContentPanel };
    }

    public WorkspaceTab(string id, string title, Control view) : this(id, title) => View = view;

    public Control View { get; }
    public StackPanel ContentPanel { get; }
    public Control Build(object? data) => View;
    public Control Build(object? data, Control? existing) => View;
    public bool Match(object? data) => ReferenceEquals(data, this);
}
