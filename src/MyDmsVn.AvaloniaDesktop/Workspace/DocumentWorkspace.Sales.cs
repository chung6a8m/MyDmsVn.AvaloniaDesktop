using Avalonia.Controls;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed partial class DocumentWorkspace
{
    private readonly SalesWorkspaceViewModel? _sales;
    private readonly List<SalesDocument> _salesTabs = [];
    private WorkspaceTab? _salesPage;
    private SalesDocument? _approvedSaleClose;

    private void AddSalesPage()
    {
        if (_sales is null)
            return;
        _salesPage = new WorkspaceTab("sales", "Bán hàng", new SalesWorkspaceView { DataContext = _sales });
        _factory.AddDockable(Home, _salesPage);
        _sales.ActivateExisting = ActivateSale;
        _sales.OpenRequested += OpenSale;
    }

    public void ShowSales()
    {
        if (_salesPage is null)
            AddSalesPage();
        if (_salesPage is not { } page)
            return;
        Activate(page);
        if (_sales!.IsOnline && _sales.Sales.Count == 0)
            _sales.SearchCommand.Execute(null);
        else
            _sales.RefreshDraftsCommand.Execute(null);
    }

    private void UpdateSalesScope()
    {
        if (_sales is null)
            return;
        var onlineGeneration = HasOfflineDraftScope ? null : _session.Current?.Generation;
        _sales.SetScope(_draftScope, onlineGeneration);
        foreach (var tab in _salesTabs)
        {
            bool visible = tab.Editor.Scope == _draftScope;
            tab.Editor.SetOnline(visible ? onlineGeneration : null);
            if (!visible && tab.Owner == Home)
            {
                if (Home.ActiveDockable == tab)
                    Activate(_salesPage!);
                Home.VisibleDockables!.Remove(tab);
                tab.Owner = null;
            }
            else if (visible && tab.Owner is null)
            {
                _factory.AddDockable(Home, tab);
            }
        }
    }

    private bool ActivateSale(string key, long? id)
    {
        var tab = _salesTabs.FirstOrDefault(document => document.Owner == Home && document.Editor.Scope == _draftScope &&
            (document.Editor.Key == key || id.HasValue && document.Editor.ServerId == id));
        if (tab is null)
            return false;
        Activate(tab);
        return true;
    }

    private void OpenSale(SalesEditorViewModel editor)
    {
        if (editor.Scope != _draftScope || _disposed)
        {
            editor.Dispose();
            return;
        }
        var tab = new SalesDocument(editor);
        _salesTabs.Add(tab);
        _factory.AddDockable(Home, tab);
        Activate(tab);
    }

    private async Task<bool> SaveSalesTabsAsync()
    {
        foreach (var tab in _salesTabs.ToArray())
        {
            if (tab.Editor.Busy || tab.Editor.HasChanges && !await tab.Editor.SaveLocalAsync())
                return false;
        }
        return _salesTabs.All(tab => !tab.Editor.HasChanges && !tab.Editor.Busy);
    }

    private bool CanCloseSales(SalesDocument tab)
    {
        if (_disposed || _confirming || tab.Editor.Busy)
            return false;
        if (_approvedSaleClose == tab || !tab.Editor.HasChanges)
            return true;
        Dispatcher.UIThread.Post(() => _ = ConfirmSalesCloseAsync(tab));
        return false;
    }

    private async Task ConfirmSalesCloseAsync(SalesDocument tab)
    {
        if (_confirming || _disposed || tab.Owner != Home || tab.Editor.Busy)
            return;
        _confirming = true;
        bool close;
        try
        {
            close = await tab.Editor.SaveLocalAsync() || await new DiscardDialog(closingApp: false).ShowDialog<bool>(_window);
        }
        finally
        {
            _confirming = false;
        }
        if (!close || _disposed || tab.Owner != Home)
            return;
        _approvedSaleClose = tab;
        try
        {
            _factory.CloseDockable(tab);
        }
        finally
        {
            _approvedSaleClose = null;
        }
    }

    private void RemoveSalesTab(SalesDocument tab)
    {
        if (_salesTabs.Remove(tab))
            tab.Editor.Dispose();
        if (Home.ActiveDockable == _salesPage)
            _sales?.RefreshDraftsCommand.Execute(null);
    }

    private void DisposeSales()
    {
        foreach (var tab in _salesTabs)
            tab.Editor.Dispose();
        _salesTabs.Clear();
        if (_sales is not null)
        {
            _sales.OpenRequested -= OpenSale;
            _sales.ActivateExisting = null;
            _sales.Dispose();
        }
    }

    private sealed class SalesDocument : WorkspaceTab
    {
        public SalesDocument(SalesEditorViewModel editor)
            : base("sale-" + Guid.NewGuid().ToString("N"), editor.Title, new SalesEditorView(editor))
        {
            Editor = editor;
            CanClose = true;
            editor.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(SalesEditorViewModel.Title))
                    Title = editor.Title;
            };
        }

        public SalesEditorViewModel Editor { get; }
    }
}
