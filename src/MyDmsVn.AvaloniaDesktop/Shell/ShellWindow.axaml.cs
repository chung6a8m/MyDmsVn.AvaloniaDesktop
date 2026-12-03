using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDmsVn.AvaloniaDesktop.Features.Catalog;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.AvaloniaDesktop.Features.Inventory;
using MyDmsVn.AvaloniaDesktop.Features.Security;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Shell;

internal sealed partial class ShellWindow : Window, IDisposable
{
    private readonly ShellViewModel _viewModel;
    private readonly IWorkspaceLayoutStore _layoutStore;
    private readonly Size _minimumSize;
    private readonly ConnectionViewModel _connection;
    private readonly ProductsViewModel? _products;
    private readonly CatalogWorkspaceViewModel? _catalog;
    private readonly InventoryViewModel? _inventory;
    private readonly SecurityViewModel? _security;
    private bool _confirmingCatalog;
    private WorkspaceBounds? _normalBounds;
    private bool _approvedExit;
    private bool _exitPending;

    public Task Startup { get; private set; } = Task.CompletedTask;

    public ShellWindow(ShellLifetime lifetime, ShellViewModel viewModel, IWorkspaceLayoutStore layoutStore,
        ConnectionViewModel connectionViewModel, ILocalDraftStore draftStore, ProductsViewModel? products = null,
        CatalogWorkspaceViewModel? catalog = null, SalesWorkspaceViewModel? sales = null,
        ReceiptWorkspaceViewModel? receipts = null, InventoryViewModel? inventory = null,
        SecurityViewModel? security = null)
    {
        _viewModel = viewModel;
        _layoutStore = layoutStore;
        InitializeComponent();
        _minimumSize = new Size(MinWidth, MinHeight);
        DataContext = viewModel;
        _connection = connectionViewModel;
        ConnectionHost.DataContext = _connection;
        _products = products;
        ProductsHost.DataContext = _products;
        ProductsButton.IsVisible = _products is not null;
        _catalog = catalog;
        CatalogHost.DataContext = catalog;
        CatalogButton.IsVisible = catalog is not null;
        CatalogButton.Content = ShellText.Get("Catalog");
        _inventory = inventory;
        InventoryHost.DataContext = inventory;
        InventoryButton.IsVisible = inventory is not null;
        InventoryButton.Content = ShellText.Get("Inventory");
        _security = security;
        SecurityHost.DataContext = security;
        SecurityButton.IsVisible = security is not null;
        SecurityButton.Content = ShellText.Get("Security");
        Title = Brand.Text = ShellText.Get("AppTitle");
        WorkspaceButton.Content = ShellText.Get("Workspace");
        SettingsButton.Content = ShellText.Get("Settings");
        ConnectionButton.Content = ShellText.Get("Connection");
        ProductsButton.Content = ShellText.Get("Products");
        ToolTip.SetTip(WorkspaceButton, "Ctrl+1");
        ToolTip.SetTip(SettingsButton, "Ctrl+2");
        ToolTip.SetTip(ConnectionButton, "Ctrl+5");
        ToolTip.SetTip(ProductsButton, "Ctrl+6");
        ToolTip.SetTip(CatalogButton, "Ctrl+7");
        ToolTip.SetTip(InventoryButton, "Ctrl+8");
        ToolTip.SetTip(SecurityButton, "Ctrl+9");
        AutomationProperties.SetName(ThemePicker, ShellText.Get("Theme"));
        ThemePicker.ItemsSource = new[] { ShellText.Get("System"), ShellText.Get("Light"), ShellText.Get("Dark") };

        var layout = _layoutStore.Load();
        Documents = new DocumentWorkspace(this, layout, _connection.Session, draftStore, sales, receipts);
        SalesButton.IsVisible = sales is not null;
        SalesButton.Click += (_, _) =>
        {
            if (IsConfirming)
                return;
            ShowPage(ShellPageKind.Workspace);
            Documents.ShowSales();
        };
        ReceiptsButton.IsVisible = receipts is not null;
        ReceiptsButton.Click += (_, _) =>
        {
            if (IsConfirming)
                return;
            ShowPage(ShellPageKind.Workspace);
            Documents.ShowReceipts();
        };
        _connection.PrepareActorChangeAsync = PrepareActorChangeAsync;
        _connection.LockOfflineDraftsAsync = Documents.LockOfflineDraftsAsync;
        UpdateOfflineDraftScope(Documents.HasOfflineDraftScope);
        Documents.OfflineDraftScopeChanged += UpdateOfflineDraftScope;
        WorkspaceHost.Factory = Documents.Factory;
        WorkspaceHost.Layout = Documents.Root;
        _normalBounds = layout?.Window;
        if (_normalBounds is { } saved)
            ApplyBounds(saved);

        viewModel.NavigationRequested += ShowPage;
        viewModel.PropertyChanged += OnViewModelChanged;
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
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
    public string? ActivePageTitle => ProductsHost.IsVisible ? ShellText.Get("Products")
        : CatalogHost.IsVisible ? ShellText.Get("Catalog") : InventoryHost.IsVisible ? ShellText.Get("Inventory")
        : SecurityHost.IsVisible ? ShellText.Get("Security")
        : ConnectionHost.IsVisible ? ShellText.Get("Connection") : Documents.Home.ActiveDockable?.Title;
    public bool HasActiveDockPage => Documents.Home.ActiveDockable is WorkspaceTab page &&
        this.GetVisualDescendants().Any(visual => ReferenceEquals(visual, page.View));

    private bool IsConfirming => Documents.IsConfirming || _confirmingCatalog;
    private bool HasCatalogChanges => _catalog?.HasChanges == true || _products is { } products &&
        (products.HasUnsavedChanges || products.HasRetainedUnsavedChanges);
    internal bool NeedsCloseGuard => !_approvedExit &&
        (IsConfirming || Documents.HasDirtyDocuments || HasCatalogChanges);

    private void ShowPage(ShellPageKind page)
    {
        if (IsConfirming || (page == ShellPageKind.Products && _products is null)
            || (page == ShellPageKind.Catalog && _catalog is null)
            || (page == ShellPageKind.Inventory && _inventory is null)
            || (page == ShellPageKind.Security && _security is null))
            return;
        if (ConnectionHost.IsVisible && page != ShellPageKind.Connection)
            ConnectionHost.Deactivate();
        if (InventoryHost.IsVisible && page != ShellPageKind.Inventory)
            _inventory?.Deactivate();
        if (SecurityHost.IsVisible && page != ShellPageKind.Security)
            _security?.Deactivate();

        ConnectionHost.IsVisible = page == ShellPageKind.Connection;
        ProductsHost.IsVisible = page == ShellPageKind.Products;
        CatalogHost.IsVisible = page == ShellPageKind.Catalog;
        InventoryHost.IsVisible = page == ShellPageKind.Inventory;
        SecurityHost.IsVisible = page == ShellPageKind.Security;
        WorkspaceHost.IsVisible = page is ShellPageKind.Workspace or ShellPageKind.Settings;

        if (ConnectionHost.IsVisible)
            ConnectionHost.FocusInitialInput();
        else if (ProductsHost.IsVisible)
            _products?.Activate();
        else if (CatalogHost.IsVisible)
            _catalog?.Activate();
        else if (InventoryHost.IsVisible)
            _inventory?.Activate();
        else if (SecurityHost.IsVisible)
            _security?.Activate();
        else
            Documents.ShowPage(page);
    }

    private void UpdateOfflineDraftScope(bool enabled) => _connection.HasOfflineDraftScope = enabled;

    private async Task<bool> PrepareActorChangeAsync()
    {
        var catalogSession = _connection.Session.Current;
        if (IsConfirming || !await Documents.PrepareActorChangeAsync())
            return false;
        var dirtyProducts = _products?.HasUnsavedChanges == true ? _products : null;
        var dirtyPages = _catalog?.Pages.Where(page => page.HasUnsavedChanges).ToArray() ?? [];
        if (catalogSession is null || (dirtyProducts is null && dirtyPages.Length == 0))
            return true;

        _confirmingCatalog = true;
        try
        {
            var discard = await new DiscardDialog("ConfirmClose", "DiscardProductQuestion", "DiscardEdits")
                .ShowDialog<bool>(this);
            if (discard)
            {
                dirtyProducts?.DiscardCurrentEditor(catalogSession);
                foreach (var page in dirtyPages)
                    page.DiscardCurrentEditor(catalogSession);
            }
            return discard;
        }
        finally
        {
            _confirmingCatalog = false;
        }
    }

    private void OnShortcut(object? sender, KeyEventArgs args)
    {
        if (IsConfirming)
            return;
        if (args.KeyModifiers == KeyModifiers.Control)
        {
            switch (args.Key)
            {
                case Key.D5:
                    ShowPage(ShellPageKind.Connection);
                    args.Handled = true;
                    return;
                case Key.D6 when _products is not null:
                    ShowPage(ShellPageKind.Products);
                    args.Handled = true;
                    return;
                case Key.D7 when _catalog is not null:
                    ShowPage(ShellPageKind.Catalog);
                    args.Handled = true;
                    return;
                case Key.D8 when _inventory is not null:
                    ShowPage(ShellPageKind.Inventory);
                    args.Handled = true;
                    return;
                case Key.D9 when _security is not null:
                    ShowPage(ShellPageKind.Security);
                    args.Handled = true;
                    return;
                case Key.D1 or Key.D2 or Key.D3 or Key.D4 when !WorkspaceHost.IsVisible:
                    ShowPage(args.Key == Key.D2 ? ShellPageKind.Settings : ShellPageKind.Workspace);
                    break;
            }
        }
        if (WorkspaceHost.IsVisible)
            args.Handled |= Documents.HandleShortcut(args);
    }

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
            if (!_exitPending && !IsConfirming)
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
            if (await Documents.ConfirmAppCloseAsync(HasCatalogChanges) && IsVisible)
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
        _viewModel.NavigationRequested -= ShowPage;
        _viewModel.PropertyChanged -= OnViewModelChanged;
        ConnectionHost.Deactivate();
        _products?.Dispose();
        _catalog?.Dispose();
        _inventory?.Dispose();
        _security?.Dispose();
        Documents.OfflineDraftScopeChanged -= UpdateOfflineDraftScope;
        _connection.PrepareActorChangeAsync = null;
        _connection.LockOfflineDraftsAsync = null;
        Documents.Dispose();
    }
}
