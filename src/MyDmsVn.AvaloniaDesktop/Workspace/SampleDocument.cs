using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.AvaloniaDesktop.Shell;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed class SampleDocument : WorkspaceTab
{
    public SampleDocument(string id, string title, Action<SampleDocument> toggleFloating) : base(id, title)
    {
        CanClose = true;
        CanFloat = true;
        Editor = new SampleEditorViewModel();
        Input = new TextBox
        {
            Name = "SampleInput",
            PlaceholderText = ShellText.Get("SampleInput"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
        };
        AutomationProperties.SetName(Input, ShellText.Get("SampleInput"));
        Input.Bind(TextBox.TextProperty, new Binding(nameof(SampleEditorViewModel.Text))
        {
            Source = Editor,
            Mode = BindingMode.TwoWay,
        });
        Toggle = new Button();
        Toggle.Click += (_, _) => toggleFloating(this);
        UpdatePlacement(floating: false);
        var dirty = new TextBlock { Text = ShellText.Get("Unsaved") };
        dirty.Bind(Visual.IsVisibleProperty, new Binding(nameof(SampleEditorViewModel.IsDirty)) { Source = Editor });

        ContentPanel.Children.Add(new TextBlock { Text = ShellText.Get("SampleDescription"), TextWrapping = TextWrapping.Wrap });
        ContentPanel.Children.Add(Input);
        ContentPanel.Children.Add(dirty);
        ContentPanel.Children.Add(Toggle);
    }

    public SampleEditorViewModel Editor { get; }
    public TextBox Input { get; }
    private Button Toggle { get; }

    public void UpdatePlacement(bool floating) =>
        Toggle.Content = ShellText.Get(floating ? "Redock" : "Float");
}
