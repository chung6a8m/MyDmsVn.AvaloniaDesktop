using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Documents;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal sealed partial class ShellWindow : Window, IDisposable
{
    private readonly ShellViewModel _viewModel;
    private readonly IWorkspaceLayoutStore _layoutStore;
    private readonly Size _minimumSize;
    private WorkspaceBounds? _normalBounds;
    private bool _approvedExit;
    private bool _exitPending;

    public Task Startup { get; private set; } = Task.CompletedTask;

    public ShellWindow(ShellLifetime lifetime, ShellViewModel viewModel, IWorkspaceLayoutStore layoutStore)
    {
        _viewModel = viewModel;
        _layoutStore = layoutStore;
        InitializeComponent();
        _minimumSize = new Size(MinWidth, MinHeight);
        DataContext = viewModel;
        Title = Brand.Text = ShellText.Get("AppTitle");
        WorkspaceButton.Content = ShellText.Get("Workspace");
        SettingsButton.Content = ShellText.Get("Settings");
        ToolTip.SetTip(WorkspaceButton, "Ctrl+1");
        ToolTip.SetTip(SettingsButton, "Ctrl+2");
        AutomationProperties.SetName(ThemePicker, ShellText.Get("Theme"));
        ThemePicker.ItemsSource = new[] { ShellText.Get("System"), ShellText.Get("Light"), ShellText.Get("Dark") };

        var layout = _layoutStore.Load();
        Documents = new DocumentWorkspace(this, layout);
        WorkspaceHost.Factory = Documents.Factory;
        WorkspaceHost.Layout = Documents.Root;
        _normalBounds = layout?.Window;
        if (_normalBounds is { } saved)
            ApplyBounds(saved);

        viewModel.NavigationRequested += Documents.ShowPage;
        viewModel.PropertyChanged += OnViewModelChanged;
        AddHandler(KeyDownEvent, (_, args) => args.Handled |= Documents.HandleShortcut(args), RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            if (layout?.Window is { } restored)
            {
                ApplyBounds(restored);
                if (restored.Maximized)
                    WindowState = WindowState.Maximized;
            }
            Screens.Changed += OnScreensChanged;
            PositionChanged += OnPositionChanged;
            SizeChanged += OnSizeChanged;
            CaptureNormalBounds();
            Documents.RestoreFloating();
            Startup = viewModel.StartAsync();
        };
        Closing += OnClosingRequested;
        Closed += (_, _) =>
        {
            Screens.Changed -= OnScreensChanged;
            PositionChanged -= OnPositionChanged;
            SizeChanged -= OnSizeChanged;
            lifetime.Stop();
            Dispose();
        };
    }

    internal DocumentWorkspace Documents { get; }
    public string? ActivePageTitle => Documents.Home.ActiveDockable?.Title;
    public bool HasActiveDockPage => Documents.Home.ActiveDockable is WorkspaceTab page &&
        this.GetVisualDescendants().Any(visual => ReferenceEquals(visual, page.View));

    internal bool NeedsCloseGuard => !_approvedExit && (Documents.IsConfirming || Documents.HasDirtyDocuments);

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(ShellViewModel.SelectedTheme))
        {
            RequestedThemeVariant = _viewModel.SelectedTheme switch
            {
                1 => ThemeVariant.Light,
                2 => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }

    private void OnClosingRequested(object? sender, WindowClosingEventArgs args)
    {
        if (NeedsCloseGuard)
        {
            args.Cancel = true;
            if (!_exitPending && !Documents.IsConfirming)
            {
                _exitPending = true;
                Dispatcher.UIThread.Post(() => _ = ConfirmExitAsync());
            }
            return;
        }
        CaptureNormalBounds();
        _layoutStore.Save(Documents.Capture(_normalBounds is { } bounds
            ? bounds with { Maximized = WindowState == WindowState.Maximized }
            : null));
    }

    private async Task ConfirmExitAsync()
    {
        try
        {
            if (await Documents.ConfirmAppCloseAsync() && IsVisible)
            {
                _approvedExit = true;
                Close();
            }
        }
        finally
        {
            _exitPending = false;
        }
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs args) => CaptureNormalBounds();
    private void OnSizeChanged(object? sender, SizeChangedEventArgs args) => CaptureNormalBounds();

    private void CaptureNormalBounds()
    {
        if (WindowState == WindowState.Normal && ClientSize.Width >= 1 && ClientSize.Height >= 1)
            _normalBounds = new WorkspaceBounds(Position.X, Position.Y, (int)ClientSize.Width, (int)ClientSize.Height, false);
    }

    private void OnScreensChanged(object? sender, EventArgs args)
    {
        if (_normalBounds is { } bounds && WindowState == WindowState.Normal)
            ApplyBounds(bounds);
    }

    private void ApplyBounds(WorkspaceBounds bounds)
    {
        var screens = Screens.All.Select(screen => new WorkspaceScreen(screen.WorkingArea, screen.Scaling, screen.IsPrimary)).ToArray();
        if (screens.Length == 0)
            return;
        var decoration = IsVisible && FrameSize is { } frame
            ? new Size(Math.Max(0, frame.Width - ClientSize.Width), Math.Max(0, frame.Height - ClientSize.Height))
            : default;
        var requested = bounds with
        {
            Width = Math.Max((int)_minimumSize.Width, bounds.Width),
            Height = Math.Max((int)_minimumSize.Height, bounds.Height),
        };
        var fitted = WorkspaceGeometry.Fit(requested, screens, decoration);
        WindowStartupLocation = WindowStartupLocation.Manual;
        MinWidth = Math.Min(_minimumSize.Width, fitted.Width);
        MinHeight = Math.Min(_minimumSize.Height, fitted.Height);
        Width = fitted.Width;
        Height = fitted.Height;
        Position = new PixelPoint(fitted.X, fitted.Y);
        _normalBounds = fitted;
    }

    public void Dispose()
    {
        _viewModel.NavigationRequested -= Documents.ShowPage;
        _viewModel.PropertyChanged -= OnViewModelChanged;
        Documents.Dispose();
    }
}
