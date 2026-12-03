using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Controls;
using MyDmsVn.AvaloniaDesktop.Features.Printing;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;

internal sealed record ReceiptListItem(ReceiptDetail Detail)
{
    public long ReceiptId => Detail.ReceiptId;
    public string ReceiptNumber => Detail.ReceiptNumber;
    public DateOnly ReceiptDate => Detail.ReceiptDate;
    public DocumentStatus Status => Detail.Status;
    public string StatusLabel => Status == DocumentStatus.Posted ? "Đã ghi sổ" : "Nháp";
    public string WarehouseLabel => Detail.Warehouse.DisplayName ?? $"Kho ID {Detail.Warehouse.Id}";
}

internal sealed record SavedReceipt(string Key, string Label);

internal sealed partial class ReceiptWorkspaceViewModel(
    ISessionClient session, IReadApi reads, ReceiptDrafts drafts, ILocalDraftIndex index,
    ReceiptWriteService writes, DocumentPreviewWorkflow? preview = null) : ObservableObject, IDisposable
{
    internal const string Prefix = ReceiptDrafts.KeyPrefix;
    private DraftScope? _scope;
    private long? _generation;
    private CancellationTokenSource? _request;
    private ReadPage<ReceiptDetail>? _page;
    private ReceiptQuery? _query;
    private bool _disposed;

    public event Action<ReceiptEditorViewModel>? OpenRequested;
    public Func<string, long?, bool>? ActivateExisting { get; set; }

    public ObservableCollection<ReceiptListItem> Receipts { get; } = [];
    public ObservableCollection<SavedReceipt> SavedDrafts { get; } = [];
    [ObservableProperty] private ReceiptListItem? _selectedReceipt;
    [ObservableProperty] private SavedReceipt? _selectedDraft;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    public bool IsOnline => IsWithinScope(_scope, _generation, session.Current);
    public bool CanEditLocal => _scope is not null;

    internal static bool IsWithinScope(DraftScope? scope, long? generation, SessionSnapshot? current) =>
        scope is not null && generation.HasValue && current?.Generation == generation &&
        current.Identity.UserId == scope.ActorUserId && current.Profile.Name == scope.Profile &&
        PendingOperation.CanonicalOrigin(current.Profile.Origin) == scope.Origin;

    public bool CanPreview => !_disposed && IsOnline && !Busy && SelectedReceipt is not null
        && preview?.CanBegin(PrintDocument.Receipt, _generation) == true;

    internal Task ShowPreviewAsync(Window owner) => CanPreview && SelectedReceipt is { } selected
        ? preview!.ShowAsync(owner, PrintDocument.Receipt, selected.ReceiptId, _generation)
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
        Receipts.Clear();
        SelectedReceipt = null;
        _page = null;
        _query = null;
        Message = scope is null ? "Đăng nhập để mở chứng từ nhập hàng." : "";
        NotifyCommands();
    }

    [RelayCommand(CanExecute = nameof(IsOnline), AllowConcurrentExecutions = true)]
    private Task SearchAsync() => LoadPageAsync(new ReceiptQuery(Search: string.IsNullOrWhiteSpace(Search) ? null : Search.Trim()));

    [RelayCommand(CanExecute = nameof(CanPageNext))]
    private Task NextAsync() => _query is { } query
        ? LoadPageAsync(query with { PageNumber = query.PageNumber + 1 }) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanPagePrevious))]
    private Task PreviousAsync() => _query is { } query
        ? LoadPageAsync(query with { PageNumber = query.PageNumber - 1 }) : Task.CompletedTask;

    private bool CanPageNext() => IsOnline && !Busy && _page is { } page
        && page.PageNumber < int.MaxValue && (long)page.PageNumber * page.PageSize < page.TotalCount;
    private bool CanPagePrevious() => IsOnline && !Busy && _page?.PageNumber > 1;

    private Task LoadPageAsync(ReceiptQuery query) => RunAsync(async (scope, request) =>
    {
        var page = await OnlineRead(() => reads.ListReceiptsAsync(query, request.Token));
        if (!IsCurrent(scope, request))
            return;
        SelectedReceipt = null;
        Receipts.Clear();
        foreach (var item in page.Items)
            Receipts.Add(new ReceiptListItem(item));
        _page = page;
        _query = query with { PageNumber = page.PageNumber, PageSize = page.PageSize };
        Message = Receipts.Count == 0 ? "Không có phiếu phù hợp." : $"Trang {page.PageNumber} · {page.TotalCount} phiếu";
        await LoadSavedAsync(scope, request);
    });

    [RelayCommand(CanExecute = nameof(CanEditLocal), AllowConcurrentExecutions = true)]
    private Task RefreshDraftsAsync() => RunAsync(LoadSavedAsync);

    private async Task LoadSavedAsync(DraftScope scope, CancellationTokenSource request)
    {
        var keys = await index.ListKeysAsync(scope, Prefix, request.Token);
        var saved = new List<SavedReceipt>();
        foreach (var key in keys)
        {
            try
            {
                if (await drafts.ReadAsync(scope, key, request.Token) is { } edit)
                {
                    string title = edit.ReceiptNumber ?? "Phiếu nhập mới";
                    var date = edit.ReceiptDate?.ToString("d", CultureInfo.CurrentCulture) ?? "chưa chọn ngày";
                    var pending = edit.PendingIdentity is null ? "" : " · Chờ đối soát";
                    saved.Add(new SavedReceipt(key, $"{title} · {date} · {edit.Lines.Count} dòng{pending}"));
                }
            }
            catch (Exception error) when (ReceiptEditorViewModel.IsStorageFailure(error))
            {
                saved.Add(new SavedReceipt(key, "Nháp không đọc được"));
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
        var edit = new ReceiptEdit(DateOnly.FromDateTime(DateTime.Today), null, null, null,
            CultureInfo.CurrentCulture.Name, []);
        Open(scope, NewKey(), edit, true, false);
    }

    [RelayCommand(CanExecute = nameof(CanOpenReceipt))]
    private Task OpenReceiptAsync() => SelectedReceipt is { } row ? RunAsync(async (scope, request) =>
    {
        string key = row.Status == DocumentStatus.Posted ? PostedKey(row.ReceiptId) : NewKey();
        // A locally created tab keeps its draft key after the server assigns an ID.
        // Prefer a correlated operation even when the server list already shows Posted.
        (string Key, ReceiptEdit Edit)? localDraft = null;
        foreach (string candidate in await index.ListKeysAsync(scope, Prefix, request.Token))
        {
            ReceiptEdit? saved;
            try
            {
                saved = await drafts.ReadAsync(scope, candidate, request.Token);
            }
            catch (Exception error) when (ReceiptEditorViewModel.IsStorageFailure(error))
            {
                continue;
            }
            if (!IsCurrent(scope, request))
                return;
            if (saved?.ReceiptId != row.ReceiptId)
                continue;
            if (saved.PendingIdentity is not null)
            {
                Open(scope, candidate, saved, false, true, matchExactKey: true);
                return;
            }
            if (row.Status == DocumentStatus.Draft)
                localDraft ??= (candidate, saved);
        }

        if (ActivateExisting?.Invoke(key, row.Status == DocumentStatus.Draft ? row.ReceiptId : null) == true)
            return;
        if (localDraft is { } existing)
        {
            Open(scope, existing.Key, existing.Edit, false, true);
            return;
        }
        var detail = await OnlineRead(() => reads.GetReceiptAsync(row.ReceiptId, request.Token));
        if (IsCurrent(scope, request))
            Open(scope, detail.Status == DocumentStatus.Posted ? PostedKey(detail.ReceiptId) : key,
                ReceiptEdit.FromServer(detail, CultureInfo.CurrentCulture),
                false, false,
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
            Open(scope, row.Key, edit, false, true, matchExactKey: edit.IsPosted || edit.PendingIdentity is not null);
    }) : Task.CompletedTask;

    private bool CanOpenReceipt() => IsOnline && !Busy && SelectedReceipt is not null;
    private bool CanOpenDraft() => CanEditLocal && !Busy && SelectedDraft is not null;
    partial void OnSelectedReceiptChanged(ReceiptListItem? value)
    {
        OpenReceiptCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanPreview));
    }
    partial void OnSelectedDraftChanged(SavedReceipt? value) => OpenDraftCommand.NotifyCanExecuteChanged();
    partial void OnBusyChanged(bool value) => NotifyCommands();

    private void Open(DraftScope scope, string key, ReceiptEdit edit, bool isNew, bool hasExistingDraft,
        bool matchExactKey = false)
    {
        if (ActivateExisting?.Invoke(key, matchExactKey ? null : edit.ReceiptId) == true)
            return;
        var editor = new ReceiptEditorViewModel(session, reads, writes, drafts, scope, key, edit, isNew, hasExistingDraft);
        editor.SetOnline(_generation);
        if (OpenRequested is { } open)
            open(editor);
        else
            editor.Dispose();
    }

    private static string PostedKey(long id) => "receipt-posted:" + id.ToString(CultureInfo.InvariantCulture);

    private static string NewKey() => Prefix + Guid.NewGuid().ToString("N");

    private async Task<T> OnlineRead<T>(Func<Task<T>> read)
    {
        Task<T>? task = null;
        if (session.Current is not { } current || !IsWithinScope(_scope, _generation, current) ||
            !session.TryRunIfCurrent(current, () => task = read()))
            throw new OperationCanceledException();
        var result = await task!;
        if (!IsOnline || session.Current?.Generation != current.Generation)
            throw new OperationCanceledException();
        return result;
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
        catch (ClientApiException error) when (error.Failure == ApiFailure.Forbidden)
        {
            if (IsCurrent(scope, request))
                Message = "Tài khoản hiện tại thiếu quyền đọc phiếu nhập hàng.";
        }
        catch (Exception error) when (ReceiptEditorViewModel.IsStorageFailure(error) ||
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
        OpenReceiptCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _disposed = true;
        CancelRequest();
    }
}
