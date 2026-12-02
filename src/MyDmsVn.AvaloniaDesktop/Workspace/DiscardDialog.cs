using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MyDmsVn.AvaloniaDesktop.Shell;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed class DiscardDialog : Window
{
    public DiscardDialog(bool closingApp) : this("ConfirmClose",
        closingApp ? "DiscardAppQuestion" : "DiscardTabQuestion", "DiscardEdits") { }

    public DiscardDialog(string title, string question, string action)
    {
        Title = ShellText.Get(title);
        Width = 410;
        CanResize = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var keep = new Button { Name = "KeepEditing", Content = ShellText.Get("KeepEditing"), IsDefault = true, IsCancel = true };
        var discard = new Button { Name = "DiscardEdits", Content = ShellText.Get(action) };
        keep.Click += (_, _) => Close(false);
        discard.Click += (_, _) => Close(true);
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 18,
            Children =
            {
                new TextBlock
                {
                    Text = ShellText.Get(question),
                    TextWrapping = TextWrapping.Wrap,
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { keep, discard },
                },
            },
        };
        Opened += (_, _) => keep.Focus();
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Close(false);
            }
        };
    }
}
