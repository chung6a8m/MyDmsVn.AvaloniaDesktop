using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed partial class DocumentWorkspace : IDisposable
{
    private readonly ShellWindow _window;
    private readonly Dictionary<string, WorkspaceTab> _tabs = new(StringComparer.Ordinal);
    private readonly WorkspaceFactory _factory;
    private readonly string[] _restoreFloating;
    private readonly ISessionClient _session;
    private readonly ILocalDraftStore _draftStore;
    private readonly UnsavedDrafts _unsavedDrafts = new();
    private DraftScope? _draftScope;
    private long? _draftGeneration;
    private SampleDocument? _approvedTab;
    private bool _confirming;
    private bool _disposed;

    public DocumentWorkspace(ShellWindow window, WorkspaceLayout? layout, ISessionClient session, ILocalDraftStore draftStore,
        SalesWorkspaceViewModel? sales = null, ReceiptWorkspaceViewModel? receipts = null)
    {
        _window = window;
        _session = session;
        _draftStore = draftStore;
        _sales = sales;
        _receipts = receipts;

        _factory = new WorkspaceFactory(this);
        _factory.DefaultHostWindowLocator = CreateHost;
        var homePage = AddPage("workspace", "Workspace", "WorkspaceBody");
        AddPage("settings", "Settings", "SettingsBody");
        foreach (var id in new[] { "sample-a", "sample-b" })
        {
            var button = new Button { Content = SampleTitle(id) };
            ToolTip.SetTip(button, id == "sample-a" ? "Ctrl+3" : "Ctrl+4");
            button.Click += (_, _) => OpenSample(id);
            homePage.ContentPanel.Children.Add(button);
        }

        foreach (var id in layout?.Tabs ?? [])
        {
            if (IsSample(id))
                _tabs.Add(id, CreateSample(id));
        }
        _restoreFloating = layout?.FloatingTabs ?? [];
        var homeIds = (layout?.Tabs ?? ["workspace", "settings"]).Except(_restoreFloating);
        Home = new DocumentDock
        {
            Id = "shell-pages",
            IsCollapsable = false,
            CanCloseLastDockable = false,
            CanDrop = false,
            VisibleDockables = _factory.CreateList<IDockable>(homeIds.Select(id => _tabs[id]).ToArray()),
            ActiveDockable = _tabs[layout?.ActiveTab ?? "workspace"],
            DefaultDockable = homePage,
        };
        Root = _factory.CreateRootDock();
        Root.Id = "shell";
        Root.IsCollapsable = false;
        Root.VisibleDockables = _factory.CreateList<IDockable>(Home);
        Root.ActiveDockable = Home;
        Root.DefaultDockable = Home;
        _factory.InitLayout(Root);
        Home.PropertyChanged += OnHomeChanged;
        _session.Changed += OnSessionChanged;
        ReadSession();
    }

    public IRootDock Root { get; }
    public DocumentDock Home { get; }
    public Factory Factory => _factory;
    public bool IsConfirming => _confirming;
    public bool HasOfflineDraftScope { get; private set; }

    public event Action<bool>? OfflineDraftScopeChanged;
    public bool HasDirtyDocuments => HasOpenDirtyDrafts || _unsavedDrafts.HasDrafts ||
        _salesTabs.Any(tab => tab.Editor.HasChanges || tab.Editor.Busy) ||
        _receiptsTabs.Any(tab => tab.Editor.HasChanges || tab.Editor.Busy);
    private bool HasOpenDirtyDrafts => _tabs.Values.OfType<SampleDocument>().Any(tab => tab.Editor.IsDirty);

    private static bool IsSample(string id) => id is "sample-a" or "sample-b";

    private static string SampleTitle(string id) => ShellText.Get(id == "sample-a" ? "SampleA" : "SampleB");

    private WorkspaceTab AddPage(string id, string title, string body)
    {
        var page = new WorkspaceTab(id, ShellText.Get(title));
        page.ContentPanel.Children.Add(new TextBlock { Text = ShellText.Get(body), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        _tabs.Add(id, page);
        return page;
    }

    private SampleDocument CreateSample(string id)
    {
        var sample = new SampleDocument(id, SampleTitle(id), ToggleFloating, _draftStore, _unsavedDrafts);
        sample.SetDraftScope(_draftScope);
        return sample;
    }

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            ReadSession();
        else
            Dispatcher.UIThread.Post(ReadSession);
    }

    private void ReadSession()
    {
        if (_disposed)
            return;
        var current = _session.Current;
        if (current is { } session)
        {
            _draftGeneration = session.Generation;
            SetOfflineDraftScope(false);
            SetDraftScope(new DraftScope(PendingOperation.CanonicalOrigin(session.Profile.Origin),
                session.Profile.Name, session.Identity.UserId));
        }
        else if (_draftScope is not null && _session.LastFault is { } fault && fault.Generation == _draftGeneration &&
            fault.Failure is ApiFailure.Network or ApiFailure.Timeout)
        {
            SetOfflineDraftScope(true);
        }
        else if (!HasOfflineDraftScope)
        {
            SetDraftScope(null);
        }
        UpdateSalesScope();
        UpdateReceiptsScope(current?.Generation);
    }

    private void SetOfflineDraftScope(bool enabled)
    {
        if (HasOfflineDraftScope == enabled)
            return;
        HasOfflineDraftScope = enabled;
        OfflineDraftScopeChanged?.Invoke(enabled);
    }

    private void SetDraftScope(DraftScope? scope)
    {
        if (_draftScope == scope)
            return;
        _draftScope = scope;
        foreach (var sample in _tabs.Values.OfType<SampleDocument>())
            sample.SetDraftScope(scope);
    }

    public async Task<bool> LockOfflineDraftsAsync()
    {
        if (!HasOfflineDraftScope || !await PrepareActorChangeAsync() || !HasOfflineDraftScope)
            return false;
        SetOfflineDraftScope(false);
        SetDraftScope(null);
        UpdateSalesScope();
        UpdateReceiptsScope(null);
        return true;
    }

    public Task<bool> PrepareActorChangeAsync() =>
        _draftScope is null ? Task.FromResult(true) : SaveAllOpenDraftsAsync();

    private async Task<bool> SaveAllOpenDraftsAsync() =>
        await SaveOpenDraftsAsync(_tabs.Values.OfType<SampleDocument>().ToArray()) &&
        await SaveSalesTabsAsync() && await SaveReceiptsTabsAsync() && !HasOpenDirtyDrafts;

    private async Task<bool> SaveOpenDraftsAsync(IReadOnlyList<SampleDocument> samples)
    {
        if (_confirming || _disposed)
            return false;
        _confirming = true;
        try
        {
            foreach (var sample in samples)
            {
                if (sample.Editor.IsDirty && !await sample.Editor.SaveAsync())
                    return false;
            }
            return samples.All(sample => !sample.Editor.IsDirty);
        }
        finally
        {
            _confirming = false;
        }
    }

    public SampleDocument OpenSample(string id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsSample(id))
            throw new ArgumentException("Unknown sample identity.", nameof(id));
        if (!_tabs.TryGetValue(id, out var tab))
        {
            tab = CreateSample(id);
            _tabs.Add(id, tab);
            _factory.AddDockable(Home, tab);
        }
        Activate(tab);
        return (SampleDocument)tab;
    }

    public void ShowPage(ShellPageKind page) => Activate(_tabs[page == ShellPageKind.Workspace ? "workspace" : "settings"]);

    public void RestoreFloating()
    {
        var selected = Home.ActiveDockable;
        foreach (var id in _restoreFloating)
        {
            var sample = (SampleDocument)_tabs[id];
            if (sample.Owner is null)
            {
                _factory.AddDockable(Home, sample);
                Float(sample);
            }
        }
        if (selected is WorkspaceTab tab)
            Activate(tab);
    }

    public WorkspaceLayout Capture(WorkspaceBounds? bounds)
    {
        var homeIds = Home.VisibleDockables!.Select(tab => tab.Id!).Where(_tabs.ContainsKey).ToArray();
        var floating = _tabs.Values.OfType<SampleDocument>().Where(tab => tab.Owner != Home)
            .Select(tab => tab.Id!).ToArray();
        return new WorkspaceLayout([.. homeIds, .. floating], Home.ActiveDockable?.Id is { } active && homeIds.Contains(active) ? active : "workspace", bounds, floating);
    }

    public void ToggleFloating(SampleDocument sample)
    {
        if (_disposed || _confirming || !IsOpen(sample))
            return;
        if (sample.Owner == Home)
            Float(sample);
        else if (sample.Owner is IDock floating)
        {
            _factory.MoveDockable(floating, Home, sample, Home.VisibleDockables!.LastOrDefault());
            sample.UpdatePlacement(floating: false);
        }
        Activate(sample);
    }

    private void Float(SampleDocument sample)
    {
        _factory.FloatDockable(sample);
        sample.UpdatePlacement(sample.Owner != Home);
    }

    private bool IsOpen(SampleDocument sample) =>
        !sample.Editor.IsDisposed && _tabs.GetValueOrDefault(sample.Id!) == sample;

    private IDockWindow? FloatingWindow(WorkspaceTab tab) => Root.Windows?.FirstOrDefault(window =>
        window.Layout is { } layout && _factory.FindDockable(layout, item => item == tab) is not null);

    private void Activate(WorkspaceTab tab)
    {
        _factory.SetActiveDockable(tab);
        if (FloatingWindow(tab)?.Host is Window floating)
            floating.Activate();
        else if (_window.IsVisible)
            _window.Activate();
        if (tab is SampleDocument sample)
            RestoreFocus(sample);
    }

    private void OnHomeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(DocumentDock.ActiveDockable) && Home.ActiveDockable is SampleDocument sample)
            RestoreFocus(sample);
    }

    private void RestoreFocus(SampleDocument sample) => Dispatcher.UIThread.Post(() =>
    {
        if (!_disposed && IsOpen(sample) && sample.Owner is IDock dock && dock.ActiveDockable == sample)
            sample.Input.Focus();
    }, DispatcherPriority.Loaded);

    public bool HandleShortcut(KeyEventArgs args, SampleDocument? floating = null)
    {
        if (_confirming || _disposed)
            return false;
        if (args.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) &&
            args.Key is Key.PageUp or Key.PageDown && floating is null &&
            Home.ActiveDockable is SampleDocument active)
        {
            var tabs = Home.VisibleDockables!;
            var index = tabs.IndexOf(active);
            var target = index + (args.Key == Key.PageUp ? -1 : 1);
            if (target >= 0 && target < tabs.Count)
                _factory.MoveDockable(Home, active, tabs[target]);
            Activate(active);
            return true;
        }
        if (args.KeyModifiers != KeyModifiers.Control)
            return false;
        switch (args.Key)
        {
            case Key.D1:
                ShowPage(ShellPageKind.Workspace);
                return true;
            case Key.D2:
                ShowPage(ShellPageKind.Settings);
                return true;
            case Key.D3:
                OpenSample("sample-a");
                return true;
            case Key.D4:
                OpenSample("sample-b");
                return true;
            case Key.Tab when floating is null:
                var tabs = Home.VisibleDockables!;
                Activate((WorkspaceTab)tabs[(tabs.IndexOf(Home.ActiveDockable!) + 1) % tabs.Count]);
                return true;
            case Key.W when floating is null && Home.ActiveDockable is ReceiptDocument receipt:
                _factory.CloseDockable(receipt);
                return true;
            case Key.W when floating is null && Home.ActiveDockable is SalesDocument sale:
                _factory.CloseDockable(sale);
                return true;
            case Key.W when (floating ?? Home.ActiveDockable as SampleDocument) is { } sample:
                _factory.CloseDockable(sample);
                return true;
            default:
                return false;
        }
    }

    public async Task<bool> ConfirmAppCloseAsync(bool hasUnsavedProducts = false)
    {
        if (_confirming)
            return false;
        var focused = _window.FocusManager?.GetFocusedElement();
        var floatingHosts = _factory.HostWindows.OfType<Window>().Where(host => host.IsEnabled).ToArray();
        foreach (var host in floatingHosts)
            host.IsEnabled = false;
        try
        {
            var saved = await SaveAllOpenDraftsAsync();
            var confirmed = (saved && !_unsavedDrafts.HasDrafts && !hasUnsavedProducts)
                || await ConfirmAsync(_window, closingApp: true, hasUnsavedProducts);
            if (!confirmed && !_disposed)
                focused?.Focus();
            return confirmed;
        }
        finally
        {
            foreach (var host in floatingHosts)
                host.IsEnabled = true;
        }
    }

    private async Task<bool> ConfirmAsync(Window owner, bool closingApp, bool hasUnsavedProducts = false)
    {
        _confirming = true;
        try
        {
            var dialog = hasUnsavedProducts
                ? new DiscardDialog("ConfirmClose", "DiscardAppAndProductQuestion", "DiscardEdits")
                : new DiscardDialog(closingApp);
            return await dialog.ShowDialog<bool>(owner);
        }
        finally
        {
            _confirming = false;
        }
    }

    private async Task ConfirmTabCloseAsync(SampleDocument sample)
    {
        if (_disposed || _confirming || !IsOpen(sample))
            return;
        Activate(sample);
        var owner = FloatingWindow(sample)?.Host as Window ?? _window;
        if ((await SaveOpenDraftsAsync([sample]) || await ConfirmAsync(owner, closingApp: false)) &&
            !_disposed && IsOpen(sample))
        {
            _approvedTab = sample;
            try
            {
                _factory.CloseDockable(sample);
            }
            finally
            {
                _approvedTab = null;
            }
        }
        else
        {
            RestoreFocus(sample);
        }
    }

    private HostWindow CreateHost()
    {
        var host = new HostWindow();
        var theme = host.Bind(TopLevel.RequestedThemeVariantProperty,
            _window.GetObservable(TopLevel.RequestedThemeVariantProperty));
        host.Closed += (_, _) => theme.Dispose();
        host.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (FindSample(host.Window) is { } sample && HandleShortcut(args, sample))
                args.Handled = true;
        }, RoutingStrategies.Tunnel);
        return host;
    }

    private SampleDocument? FindSample(IDockWindow? window) => window?.Layout is { } layout
        ? _factory.FindDockable(layout, item => item is SampleDocument) as SampleDocument
        : null;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Changed -= OnSessionChanged;
        Home.PropertyChanged -= OnHomeChanged;
        foreach (var sample in _tabs.Values.OfType<SampleDocument>())
            sample.Editor.Dispose();
        DisposeSales();
        DisposeReceipts();
        Root.ExitWindows.Execute(null);
        _tabs.Clear();
        _unsavedDrafts.Clear();
    }

    private sealed class WorkspaceFactory(DocumentWorkspace workspace) : Factory
    {
        public override IDockWindow CreateDockWindow()
        {
            var window = base.CreateDockWindow();
            window.OwnerMode = DockWindowOwnerMode.None;
            return window;
        }

        public override bool OnDockableClosing(IDockable? dockable)
        {
            if (dockable is ReceiptDocument receipt)
                return workspace.CanCloseReceipts(receipt) && base.OnDockableClosing(receipt);
            if (dockable is SalesDocument sale)
                return workspace.CanCloseSales(sale) && base.OnDockableClosing(sale);
            if (dockable is not SampleDocument sample)
                return base.OnDockableClosing(dockable);
            if (workspace._disposed || !workspace.IsOpen(sample))
                return false;
            if (workspace._approvedTab == sample)
                return base.OnDockableClosing(sample);
            if (workspace._confirming)
                return false;
            if (!sample.Editor.IsDirty)
                return base.OnDockableClosing(sample);
            Dispatcher.UIThread.Post(() => _ = workspace.ConfirmTabCloseAsync(sample));
            return false;
        }

        public override void OnDockableClosed(IDockable? dockable)
        {
            if (dockable is SampleDocument sample && workspace.IsOpen(sample))
            {
                workspace._tabs.Remove(sample.Id!);
                sample.Editor.Dispose();
            }
            if (dockable is SalesDocument sale)
                workspace.RemoveSalesTab(sale);
            if (dockable is ReceiptDocument receipt)
                workspace.RemoveReceiptsTab(receipt);
            base.OnDockableClosed(dockable);
        }

        public override bool OnWindowClosing(IDockWindow? window)
        {
            if (workspace._disposed || workspace.FindSample(window) is not { } sample || !workspace.IsOpen(sample))
                return base.OnWindowClosing(window);
            if (!workspace._confirming)
                Dispatcher.UIThread.Post(() =>
                {
                    if (sample.Owner != workspace.Home)
                        workspace.ToggleFloating(sample);
                });
            return false;
        }
    }
}
