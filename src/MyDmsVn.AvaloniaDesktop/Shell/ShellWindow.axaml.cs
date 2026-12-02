using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using MyDmsVn.AvaloniaDesktop.Runtime;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal sealed partial class ShellWindow : Window
{
    private readonly DocumentDock _dock;
    private readonly ShellViewModel _viewModel;

    public Task Startup { get; private set; } = Task.CompletedTask;

    public ShellWindow(ShellLifetime lifetime, ShellViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Title = Brand.Text = ShellText.Get("AppTitle");
        WorkspaceButton.Content = ShellText.Get("Workspace");
        SettingsButton.Content = ShellText.Get("Settings");
        ToolTip.SetTip(WorkspaceButton, "Ctrl+1");
        ToolTip.SetTip(SettingsButton, "Ctrl+2");
        AutomationProperties.SetName(ThemePicker, ShellText.Get("Theme"));
        ThemePicker.ItemsSource = new[] { ShellText.Get("System"), ShellText.Get("Light"), ShellText.Get("Dark") };
        var factory = new Factory();
        var workspace = new ShellPage("workspace", ShellText.Get("Workspace"), ShellText.Get("WorkspaceBody"));
        var settings = new ShellPage("settings", ShellText.Get("Settings"), ShellText.Get("SettingsBody"));
        _dock = new DocumentDock
        {
            Id = "shell-pages",
            CanCloseLastDockable = false,
            CanFloat = false,
            IsCollapsable = false,
            VisibleDockables = factory.CreateList<IDockable>(workspace, settings),
            ActiveDockable = workspace,
        };
        var root = factory.CreateRootDock();
        root.Id = "shell";
        root.IsCollapsable = false;
        root.VisibleDockables = factory.CreateList<IDockable>(_dock);
        root.ActiveDockable = _dock;
        factory.InitLayout(root);
        WorkspaceHost.Factory = factory;
        WorkspaceHost.Layout = root;
        viewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ShellViewModel.ActivePage))
            {
                var page = viewModel.ActivePage == ShellPageKind.Workspace ? workspace : settings;
                if (!ReferenceEquals(_dock.ActiveDockable, page))
                    factory.SetActiveDockable(page);
            }
            if (change.PropertyName == nameof(ShellViewModel.SelectedTheme))
                RequestedThemeVariant = viewModel.SelectedTheme switch
                {
                    1 => ThemeVariant.Light,
                    2 => ThemeVariant.Dark,
                    _ => ThemeVariant.Default,
                };
        };
        _dock.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DocumentDock.ActiveDockable))
                viewModel.ActivePage = ReferenceEquals(_dock.ActiveDockable, settings)
                    ? ShellPageKind.Settings : ShellPageKind.Workspace;
        };
        AddHandler(KeyDownEvent, HandleShortcut, RoutingStrategies.Tunnel);
        Opened += (_, _) => Startup = viewModel.StartAsync();
        Closed += (_, _) => lifetime.Stop();
    }

    public string? ActivePageTitle => _dock.ActiveDockable?.Title;

    public bool HasActiveDockPage => _dock.ActiveDockable is ShellPage page &&
        this.GetVisualDescendants().Any(visual => ReferenceEquals(visual, page.View));

    private void HandleShortcut(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control)
            return;
        switch (e.Key)
        {
            case Key.D1:
                _viewModel.OpenWorkspaceCommand.Execute(null);
                break;
            case Key.D2:
                _viewModel.OpenSettingsCommand.Execute(null);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private sealed class ShellPage : Document, IRecyclingDataTemplate
    {
        public ShellPage(string id, string title, string description)
        {
            Id = id;
            Title = title;
            CanClose = false;
            CanFloat = false;
            View = new StackPanel
            {
                Margin = new Thickness(22),
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap },
                },
            };
        }

        public Control View { get; }
        public Control Build(object? data) => View;
        public Control Build(object? data, Control? existing) => View;
        public bool Match(object? data) => ReferenceEquals(data, this);
    }
}
