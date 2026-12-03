using Avalonia.Controls;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed partial class DocumentWorkspace
{
    private readonly ReceiptWorkspaceViewModel? _receipts;
    private readonly List<ReceiptDocument> _receiptsTabs = [];
    private WorkspaceTab? _receiptsPage;
    private ReceiptDocument? _approvedReceiptClose;

    private void AddReceiptsPage()
    {
        if (_receipts is null)
            return;
        _receiptsPage = new WorkspaceTab("goods-receipts", "Nhập hàng", new ReceiptWorkspaceView { DataContext = _receipts });
        _factory.AddDockable(Home, _receiptsPage);
        _receipts.ActivateExisting = ActivateReceipt;
        _receipts.OpenRequested += OpenReceipt;
    }

    public void ShowReceipts()
    {
        if (_receiptsPage is null)
            AddReceiptsPage();
        if (_receiptsPage is not { } page)
            return;
        Activate(page);
        if (_receipts!.IsOnline && _receipts.Receipts.Count == 0)
            _receipts.SearchCommand.Execute(null);
        else
            _receipts.RefreshDraftsCommand.Execute(null);
    }

    private void UpdateReceiptsScope(long? generation)
    {
        if (_receipts is null)
            return;
        var onlineGeneration = HasOfflineDraftScope ? null : generation;
        _receipts.SetScope(_draftScope, onlineGeneration);
        foreach (var tab in _receiptsTabs)
        {
            bool visible = tab.Editor.Scope == _draftScope;
            tab.Editor.SetOnline(visible ? onlineGeneration : null);
            if (!visible && tab.Owner == Home)
            {
                if (Home.ActiveDockable == tab)
                    Activate(_receiptsPage!);
                Home.VisibleDockables!.Remove(tab);
                tab.Owner = null;
            }
            else if (visible && tab.Owner is null)
            {
                _factory.AddDockable(Home, tab);
            }
        }
    }

    private bool ActivateReceipt(string key, long? id)
    {
        var tab = _receiptsTabs.FirstOrDefault(document => document.Owner == Home && document.Editor.Scope == _draftScope &&
            (document.Editor.Key == key || id.HasValue && document.Editor.ServerId == id));
        if (tab is null)
            return false;
        Activate(tab);
        return true;
    }

    private void OpenReceipt(ReceiptEditorViewModel editor)
    {
        if (editor.Scope != _draftScope || _disposed)
        {
            editor.Dispose();
            return;
        }
        var tab = new ReceiptDocument(editor);
        _receiptsTabs.Add(tab);
        _factory.AddDockable(Home, tab);
        Activate(tab);
    }

    private async Task<bool> SaveReceiptsTabsAsync()
    {
        foreach (var tab in _receiptsTabs.ToArray())
        {
            if (!await tab.Editor.SaveLocalAsync())
                return false;
        }
        return _receiptsTabs.All(tab => !tab.Editor.HasChanges && !tab.Editor.Busy);
    }

    private bool CanCloseReceipts(ReceiptDocument tab)
    {
        if (_disposed || _confirming || tab.Editor.Busy)
            return false;
        if (_approvedReceiptClose == tab)
            return true;
        if (tab.Editor.CanEdit)
            tab.Editor.CaptureGridEdit?.Invoke();
        if (!tab.Editor.HasChanges)
            return true;
        Dispatcher.UIThread.Post(() => _ = ConfirmReceiptsCloseAsync(tab));
        return false;
    }

    private async Task ConfirmReceiptsCloseAsync(ReceiptDocument tab)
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
        _approvedReceiptClose = tab;
        try
        {
            _factory.CloseDockable(tab);
        }
        finally
        {
            _approvedReceiptClose = null;
        }
    }

    private void RemoveReceiptsTab(ReceiptDocument tab)
    {
        if (_receiptsTabs.Remove(tab))
            tab.Editor.Dispose();
        if (Home.ActiveDockable == _receiptsPage)
            _receipts?.RefreshDraftsCommand.Execute(null);
    }

    private void DisposeReceipts()
    {
        foreach (var tab in _receiptsTabs)
            tab.Editor.Dispose();
        _receiptsTabs.Clear();
        if (_receipts is not null)
        {
            _receipts.OpenRequested -= OpenReceipt;
            _receipts.ActivateExisting = null;
            _receipts.Dispose();
        }
    }

    private sealed class ReceiptDocument : WorkspaceTab
    {
        public ReceiptDocument(ReceiptEditorViewModel editor)
            : base("receipt-" + Guid.NewGuid().ToString("N"), editor.Title, new ReceiptEditorView(editor))
        {
            Editor = editor;
            CanClose = true;
            editor.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ReceiptEditorViewModel.Title))
                    Title = editor.Title;
            };
        }

        public ReceiptEditorViewModel Editor { get; }
    }
}
