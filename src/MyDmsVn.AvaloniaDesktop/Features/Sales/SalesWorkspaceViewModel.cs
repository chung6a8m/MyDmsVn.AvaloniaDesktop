using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Controls;
using MyDmsVn.AvaloniaDesktop.Features.Printing;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed record SavedSale(string Key, string Label);

internal sealed partial class SalesWorkspaceViewModel(
    ISessionClient session, IReadApi reads, SalesDrafts drafts, ILocalDraftIndex index,
    SalesDraftService writes, SalesPostService posts, DocumentPreviewWorkflow? preview = null) : ObservableObject, IDisposable
{
    internal const string Prefix = "sales/";
    private DraftScope? _scope;
    private long? _generation;
    private CancellationTokenSource? _request;
    private SalesQuery? _next;
    private SalesQuery? _previous;
    private bool _disposed;

    public event Action<SalesEditorViewModel>? OpenRequested;
    public Func<string, long?, bool>? ActivateExisting { get; set; }

    public ObservableCollection<SaleSummary> Sales { get; } = [];
    public ObservableCollection<SavedSale> SavedDrafts { get; } = [];
    [ObservableProperty] private SaleSummary? _selectedSale;
    [ObservableProperty] private SavedSale? _selectedDraft;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    public bool IsOnline => _scope is not null && session.Current?.Generation == _generation && _generation.HasValue;
    public bool CanEditLocal => _scope is not null;

    public bool CanPreview => !_disposed && IsOnline && !Busy && SelectedSale is not null
        && preview?.CanBegin(PrintDocument.Sale, _generation) == true;

    internal Task ShowPreviewAsync(Window owner) => CanPreview && SelectedSale is { } selected
        ? preview!.ShowAsync(owner, PrintDocument.Sale, selected.SaleId, _generation)
        : Task.CompletedTask;

    internal void SetScope(DraftScope? scope, long? generation)
    {
        if (_scope == scope && _generation == generation)
        {
            OnPropertyChanged(nameof(CanPreview));
            return;
        }
        CancelRequest();
        if (_scope != scope)
        {
            SavedDrafts.Clear();
            SelectedDraft = null;
            Search = "";
        }
        _scope = scope;
        _generation = generation;
        Sales.Clear();
        SelectedSale = null;
        _next = _previous = null;
        Message = scope is null ? "Đăng nhập để mở chứng từ bán hàng." : "";
        NotifyCommands();
    }

    [RelayCommand(CanExecute = nameof(IsOnline), AllowConcurrentExecutions = true)]
    private Task SearchAsync() => LoadPageAsync(new SalesQuery(Search: string.IsNullOrWhiteSpace(Search) ? null : Search.Trim()));

    [RelayCommand(CanExecute = nameof(CanPageNext))]
    private Task NextAsync() => _next is { } query ? LoadPageAsync(query) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanPagePrevious))]
    private Task PreviousAsync() => _previous is { } query ? LoadPageAsync(query) : Task.CompletedTask;

    private bool CanPageNext() => IsOnline && !Busy && _next is not null;
    private bool CanPagePrevious() => IsOnline && !Busy && _previous is not null;

    private Task LoadPageAsync(SalesQuery query) => RunAsync(async (scope, request) =>
    {
        var page = await OnlineRead(s => reads.ListSalesAsync(query, request.Token));
        if (!IsCurrent(scope, request))
            return;
        Sales.Clear();
        foreach (var item in page.Items)
            Sales.Add(item);
        _next = page.NextQuery;
        _previous = page.PreviousQuery;
        Message = Sales.Count == 0 ? "Không có phiếu phù hợp." : "";
        await LoadSavedAsync(scope, request);
    });

    [RelayCommand(CanExecute = nameof(CanEditLocal), AllowConcurrentExecutions = true)]
    private Task RefreshDraftsAsync() => RunAsync(LoadSavedAsync);

    private async Task LoadSavedAsync(DraftScope scope, CancellationTokenSource request)
    {
        var keys = await index.ListKeysAsync(scope, Prefix, request.Token);
        var saved = new List<SavedSale>();
        foreach (var key in keys)
        {
            try
            {
                if (await drafts.ReadAsync(scope, key, request.Token) is { } edit)
                {
                    string title = edit.SaleNumber ?? "Phiếu bán mới";
                    var date = edit.SaleDate?.ToString("d", CultureInfo.CurrentCulture) ?? "chưa chọn ngày";
                    var pending = edit.PendingIdentity is null ? "" : " · Chờ đối soát";
                    saved.Add(new SavedSale(key, $"{title} · {date} · {edit.Lines.Count} dòng{pending}"));
                }
            }
            catch (Exception error) when (SalesEditorViewModel.IsStorageFailure(error))
            {
                saved.Add(new SavedSale(key, "Nháp không đọc được"));
            }
        }
        if (!IsCurrent(scope, request))
            return;
        var selected = SelectedDraft?.Key;
        SavedDrafts.Clear();
        foreach (var draft in saved)
            SavedDrafts.Add(draft);
        SelectedDraft = SavedDrafts.FirstOrDefault(draft => draft.Key == selected);
    }

    [RelayCommand(CanExecute = nameof(CanEditLocal))]
    private void New()
    {
        if (_scope is not { } scope)
            return;
        var edit = new SalesEdit(DateOnly.FromDateTime(DateTime.Today), null, null, null, null,
            CultureInfo.CurrentCulture.Name, []);
        Open(scope, NewKey(), edit, false, true, false);
    }

    [RelayCommand(CanExecute = nameof(CanOpenSale))]
    private Task OpenSaleAsync() => SelectedSale is { } row ? RunAsync(async (scope, request) =>
    {
        string key = row.Status == DocumentStatus.Posted ? PostedKey(row.SaleId) : NewKey();
        // A locally created tab keeps its draft key after the server assigns an ID.
        // Prefer a correlated operation even when the server list already shows Posted.
        (string Key, SalesEdit Edit)? localDraft = null;
        foreach (string candidate in await index.ListKeysAsync(scope, Prefix, request.Token))
        {
            SalesEdit? saved;
            try
            {
                saved = await drafts.ReadAsync(scope, candidate, request.Token);
            }
            catch (Exception error) when (SalesEditorViewModel.IsStorageFailure(error))
            {
                continue;
            }
            if (!IsCurrent(scope, request))
                return;
            if (saved?.SaleId != row.SaleId)
                continue;
            if (saved.PendingIdentity is not null)
            {
                Open(scope, candidate, saved, false, false, true, matchExactKey: true);
                return;
            }
            if (row.Status == DocumentStatus.Draft)
                localDraft ??= (candidate, saved);
        }

        if (ActivateExisting?.Invoke(key, row.Status == DocumentStatus.Draft ? row.SaleId : null) == true)
            return;
        if (localDraft is { } existing)
        {
            Open(scope, existing.Key, existing.Edit, false, false, true);
            return;
        }
        var detail = await OnlineRead(s => reads.GetSaleAsync(row.SaleId, request.Token));
        if (IsCurrent(scope, request))
            Open(scope, detail.Status == DocumentStatus.Posted ? PostedKey(detail.SaleId) : key,
                SalesEdit.FromServer(detail, CultureInfo.CurrentCulture),
                detail.Status != DocumentStatus.Draft, false, false, detail.TotalAmount, detail.TotalCost, detail.GrossProfit,
                matchExactKey: detail.Status == DocumentStatus.Posted);
    }) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanOpenDraft))]
    private Task OpenDraftAsync() => SelectedDraft is { } row ? RunAsync(async (scope, request) =>
    {
        if (ActivateExisting?.Invoke(row.Key, null) == true)
            return;
        var edit = await drafts.ReadAsync(scope, row.Key, request.Token);
        if (!IsCurrent(scope, request))
            return;
        if (edit is null)
            Message = "Nháp không còn trong kho cục bộ.";
        else
            Open(scope, row.Key, edit, false, false, true, matchExactKey: edit.IsPosted || edit.PendingIdentity is not null);
    }) : Task.CompletedTask;

    private bool CanOpenSale() => IsOnline && !Busy && SelectedSale is not null;
    private bool CanOpenDraft() => CanEditLocal && !Busy && SelectedDraft is not null;
    partial void OnSelectedSaleChanged(SaleSummary? value)
    {
        OpenSaleCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanPreview));
    }
    partial void OnSelectedDraftChanged(SavedSale? value) => OpenDraftCommand.NotifyCanExecuteChanged();
    partial void OnBusyChanged(bool value) => NotifyCommands();

    private void Open(DraftScope scope, string key, SalesEdit edit, bool readOnly, bool isNew, bool hasExistingDraft,
        decimal? serverTotal = null, decimal? serverCost = null, decimal? serverGrossProfit = null, bool matchExactKey = false)
    {
        if (ActivateExisting?.Invoke(key, matchExactKey ? null : edit.SaleId) == true)
            return;
        var editor = new SalesEditorViewModel(session, reads, writes, posts, drafts, scope, key, edit, readOnly, isNew,
            hasExistingDraft, serverTotal, serverCost, serverGrossProfit);
        editor.SetOnline(_generation);
        OpenRequested?.Invoke(editor);
    }

    private static string PostedKey(long id) => "sales-posted/" + id.ToString(CultureInfo.InvariantCulture);

    private static string NewKey() => Prefix + Guid.NewGuid().ToString("N");

    private Task<T> OnlineRead<T>(Func<SessionSnapshot, Task<T>> read)
    {
        Task<T>? task = null;
        if (!IsOnline || session.Current is not { } current ||
            !session.TryRunIfCurrent(current, () => task = read(current)))
            throw new OperationCanceledException();
        return task!;
    }

    private async Task RunAsync(Func<DraftScope, CancellationTokenSource, Task> action)
    {
        if (_disposed || _scope is not { } scope)
            return;
        CancelRequest();
        using var request = new CancellationTokenSource();
        _request = request;
        Busy = true;
        try
        {
            await action(scope, request);
        }
        catch (Exception error) when (SalesEditorViewModel.IsStorageFailure(error) ||
            error is ClientApiException or OperationCanceledException or ArgumentException)
        {
            if (IsCurrent(scope, request))
                Message = "Không thể tải danh sách phiếu hoặc nháp. Kiểm tra kết nối và kho nháp.";
        }
        finally
        {
            if (IsCurrent(scope, request))
            {
                _request = null;
                Busy = false;
            }
        }
    }

    private bool IsCurrent(DraftScope scope, CancellationTokenSource request) =>
        !_disposed && _scope == scope && ReferenceEquals(_request, request);

    private void CancelRequest()
    {
        var request = _request;
        _request = null;
        request?.Cancel();
        Busy = false;
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(IsOnline));
        OnPropertyChanged(nameof(CanEditLocal));
        OnPropertyChanged(nameof(CanPreview));
        SearchCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        RefreshDraftsCommand.NotifyCanExecuteChanged();
        NewCommand.NotifyCanExecuteChanged();
        OpenDraftCommand.NotifyCanExecuteChanged();
        OpenSaleCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _disposed = true;
        CancelRequest();
    }
}
