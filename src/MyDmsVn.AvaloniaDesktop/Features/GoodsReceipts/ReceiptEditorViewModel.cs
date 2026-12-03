using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;

internal sealed partial class ReceiptEditorViewModel : ObservableObject, IDisposable, IProductReader
{
    private readonly ISessionClient _session;
    private readonly IReadApi _reads;
    private readonly ReceiptWriteService _writes;
    private readonly ReceiptDrafts _drafts;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly WriteSettlementHandoff _settlement = new();
    private ReceiptEdit _baseline;
    private ReceiptEdit? _lastSaved;
    private long? _generation;
    private int _revision;
    private int _savedRevision;
    private RecoveryCheck? _reviewed;
    private bool _needsReload;
    private bool _disposed;
    private string? _warehouseDisplay;
    private string? _employeeDisplay;

    [ObservableProperty] private DateTimeOffset? _receiptDate;
    [ObservableProperty] private int? _warehouseId;
    [ObservableProperty] private int? _employeeId;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _validationMessage = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private CatalogLookup? _warehouseChoice;
    [ObservableProperty] private CatalogLookup? _employeeChoice;
    [ObservableProperty] private string _warehouseSearch = "";
    [ObservableProperty] private string _employeeSearch = "";

    public ReceiptEditorViewModel(ISessionClient session, IReadApi reads, ReceiptWriteService writes,
        ReceiptDrafts drafts, DraftScope scope, string key, ReceiptEdit edit, bool isNew, bool hasExistingDraft)
    {
        _session = session;
        _reads = reads;
        _writes = writes;
        _drafts = drafts;
        Scope = scope;
        Key = key;
        _lastSaved = hasExistingDraft ? edit : null;
        _baseline = edit;
        LoadFields(edit);
        _savedRevision = _revision;
        if (isNew)
            _revision++;
    }

    public ObservableCollection<ReceiptLineViewModel> Lines { get; } = [];
    public ObservableCollection<CatalogLookup> Warehouses { get; } = [];
    public ObservableCollection<CatalogLookup> Employees { get; } = [];
    public DraftScope Scope { get; }
    public string Key { get; }
    public long? ServerId => _baseline.ReceiptId;
    public string Title => _baseline.ReceiptNumber ?? "Phiếu nhập mới";
    public bool HasChanges => _revision != _savedRevision;
    public bool CanEdit => !_disposed && !Busy && !IsPosted && !HasPending;
    public bool IsPosted => _baseline.IsPosted;
    public bool IsOnline => !_disposed && ReceiptWorkspaceViewModel.IsWithinScope(Scope, _generation, _session.Current);
    public bool HasPending => _baseline.PendingIdentity is not null;
    public bool CanReload => IsOnline && !Busy && !HasPending && ServerId.HasValue;
    public string LocalState => HasChanges ? "Có thay đổi chưa lưu cục bộ" : "Không có thay đổi cục bộ chưa lưu";
    public string ServerState => IsPosted ? $"Đã ghi sổ · {_baseline.PostedAtUtc}"
        : HasPending ? $"Chờ đối soát · {_baseline.PendingOperationId:D}"
        : NeedsServerReview ? "Cần mở bản phiếu nhập máy chủ trước khi gửi lại"
        : ServerId.HasValue ? "Có phiên bản nháp trên máy chủ" : "Phiếu mới cục bộ";
    public decimal? PreviewTotal => Snapshot().PreviewTotal;
    public string Decision => _reviewed?.Certificate is { } certificate
        ? $"Chưa thực hiện · Quyết định {certificate.DecisionId} · Hồ sơ {certificate.CaseId}" : "";
    public string WarehouseLabel => WarehouseId is { } id ? _warehouseDisplay ?? $"ID {id}" : "Chưa chọn";
    public string EmployeeLabel => EmployeeId is { } id ? _employeeDisplay ?? $"ID {id}" : "Chưa chọn";

    internal Func<bool>? CommitGridEdit { get; set; }
    internal Action? CaptureGridEdit { get; set; }
    internal Action? ResetProductLookup { get; set; }
    internal Func<Task<bool>>? ConfirmPostIntent { get; set; }

    internal void SetOnline(long? generation)
    {
        if (_generation == generation)
            return;
        _generation = generation;
        _reviewed = null;
        ResetProductLookup?.Invoke();
        Warehouses.Clear();
        Employees.Clear();
        NotifyState();
    }

    async Task<ReadPage<Product>> IProductReader.ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken)
    {
        if (!CanEdit || _session.Current is not { } session || !StillOnline(session))
            throw new ClientApiException(ApiFailure.NoSession);
        var results = await ReadAsync(session, () => _reads.ListProductsAsync(query, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        return results;
    }

    public void AddLine()
    {
        if (!CanEdit || Lines.Count >= 200)
            return;
        AddRow(new ReceiptRawLine(Guid.NewGuid(), null, null, null, null, null, "1", "0"));
        Changed();
    }

    public void RemoveLine(ReceiptLineViewModel? line)
    {
        if (!CanEdit || line is null || !Lines.Remove(line))
            return;
        line.PropertyChanged -= LineChanged;
        Changed();
    }

    public bool MoveLine(ReceiptLineViewModel line, int offset)
    {
        int from = Lines.IndexOf(line);
        int to = from + offset;
        if (!CanEdit || from < 0 || to < 0 || to >= Lines.Count)
            return false;
        Lines.Move(from, to);
        Changed();
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanSaveLocal))]
    private Task SaveDraftAsync() => SaveLocalAsync();

    public async Task<bool> SaveLocalAsync()
    {
        if (_disposed || Busy)
            return false;
        if (CanEdit)
            CaptureGridEdit?.Invoke();
        if (!HasChanges)
            return true;
        if (!CanEdit)
            return false;
        var snapshot = Snapshot();
        int revision = _revision;
        Busy = true;
        try
        {
            if (!await PersistAsync(snapshot))
                return false;
            _savedRevision = revision;
            Message = "Đã lưu nháp trên máy này.";
            return !HasChanges;
        }
        catch (Exception error) when (IsStorageFailure(error) || error is OperationCanceledException or ArgumentException)
        {
            Message = "Không lưu được nháp cục bộ. Nội dung vẫn đang mở.";
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private Task SubmitAsync()
    {
        if (!CanSubmit() || !TryCommitGrid())
            return Task.CompletedTask;
        return RunOnlineAsync(async (session, cancellation) =>
        {
            var snapshot = Snapshot();
            IReadOnlyList<ReceiptFieldError> errors = snapshot.Validate(out _);
            if (errors.Count != 0)
            {
                ShowErrors(errors);
                Message = "Kiểm tra các trường trước khi lưu lên máy chủ.";
                return;
            }
            await WriteAsync(session, snapshot, posting: false, cancellation);
        });
    }

    [RelayCommand(CanExecute = nameof(CanPost))]
    private Task PostAsync()
    {
        if (!CanPost() || !TryCommitGrid() || !CanPost())
            return Task.CompletedTask;

        return RunOnlineAsync(async (session, cancellation) =>
        {
            var snapshot = Snapshot();
            var server = await ReadAsync(session, () => _reads.GetReceiptAsync(snapshot.ReceiptId!.Value, cancellation));
            if (server.Status != DocumentStatus.Draft || snapshot.OriginalVersion != server.Version)
            {
                _needsReload = true;
                Message = "Phiếu trên máy chủ đã thay đổi. Hãy mở lại bản máy chủ trước khi ghi sổ.";
                return;
            }
            if (!snapshot.MatchesServerDraft(server))
            {
                Message = "Nội dung cục bộ chưa khớp bản máy chủ. Hãy lưu nháp máy chủ trước khi ghi sổ.";
                return;
            }
            if (ConfirmPostIntent is null || !await ConfirmPostIntent() || !StillOnline(session))
                return;

            await WriteAsync(session, snapshot, posting: true, cancellation);
        });
    }

    private async Task WriteAsync(SessionSnapshot session, ReceiptEdit snapshot, bool posting, CancellationToken cancellation)
    {
        ValidationMessage = "";
        var draft = new ReceiptDraftWrite(Scope, Key, snapshot, _lastSaved);
        ReceiptWriteResult result;
        try
        {
            result = posting
                ? await _writes.PostAsync(session, draft, cancellation, settlement: _settlement)
                : await _writes.SubmitAsync(session, draft, cancellation, settlement: _settlement);
        }
        finally
        {
            Adopt(draft.Saved);
        }
        _settlement.Acknowledge(session, result.Recovery);
        if (StillOnline(session))
        {
            ApplyResult(result.Recovery);
            ShowErrors(result.Errors);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckAsync() => RunOnlineAsync((session, cancellation) => RecoverAsync(session, null, cancellation));

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => RunOnlineAsync((session, cancellation) => RecoverAsync(session, _reviewed, cancellation));

    private async Task RecoverAsync(SessionSnapshot session, RecoveryCheck? reviewed, CancellationToken cancellation)
    {
        var draft = new ReceiptDraftWrite(Scope, Key, Snapshot(), _lastSaved);
        RecoveryCheck result;
        try
        {
            result = reviewed is null
                ? await _writes.CheckAsync(session, draft, cancellation, settlement: _settlement)
                : await _writes.ConfirmNotExecutedAsync(session, draft, reviewed, cancellation, settlement: _settlement);
        }
        finally
        {
            Adopt(draft.Saved);
        }
        _settlement.Acknowledge(session, result);
        if (StillOnline(session))
            ApplyResult(result);
    }

    private void ApplyResult(RecoveryCheck result)
    {
        _reviewed = result.Status == RecoveryStatus.CertifiedNotExecuted ? result : null;
        if (result.Status == RecoveryStatus.ClearedForNewIntent && ServerId.HasValue)
            _needsReload = true;
        Message = result.Status switch
        {
            RecoveryStatus.Committed => IsPosted ? $"Đã ghi sổ phiếu {Title}." : $"Đã lưu nháp máy chủ {Title}.",
            RecoveryStatus.CertifiedNotExecuted => "Xem quyết định trước khi xác nhận yêu cầu cũ chưa thực hiện.",
            RecoveryStatus.ClearedForNewIntent => _needsReload
                ? "Yêu cầu cũ chưa thực hiện. Mở lại bản máy chủ trước khi chủ động gửi lần mới."
                : "Yêu cầu cũ chưa thực hiện. Có thể chủ động lưu lại nháp.",
            RecoveryStatus.AdmissionRejected => "Yêu cầu chưa được chấp nhận. Xem lỗi bên dưới.",
            RecoveryStatus.DifferentActor => "Đăng nhập bằng tài khoản đã gửi yêu cầu để đối soát.",
            RecoveryStatus.Incompatible => "Máy chủ chưa hỗ trợ giao thức của yêu cầu này.",
            RecoveryStatus.StorageUnavailable => "Không thể đọc hoặc ghi kho nháp và nhật ký thao tác.",
            _ when HasPending => "Chưa xác định được kết quả. Chọn Đối soát yêu cầu để kiểm tra.",
            _ => "Chưa gửi yêu cầu. Kiểm tra nhật ký thao tác trước khi tiếp tục."
        };
    }

    public Task ReloadServerAsync() => CanReload ? RunOnlineAsync(async (session, cancellation) =>
    {
        if (ServerId is not { } id)
            return;
        var detail = await ReadAsync(session, () => _reads.GetReceiptAsync(id, cancellation));
        if (detail.ReceiptId != id || IsPosted && (detail.Status != DocumentStatus.Posted ||
            !SamePostedTime(_baseline.PostedAtUtc, detail.PostedAtUtc)))
        {
            Message = "Chi tiết máy chủ chưa khớp với phiếu đã xác nhận.";
            return;
        }
        var candidate = ReceiptEdit.FromServer(detail, CultureInfo.GetCultureInfo(_baseline.CultureName));
        var existing = Lines.Where(line => line.Raw.ReceiptLineId.HasValue)
            .ToDictionary(line => line.Raw.ReceiptLineId!.Value, line => line.Raw);
        candidate = candidate with
        {
            Lines = candidate.Lines.Select(line =>
                line.ReceiptLineId is { } lineId && existing.TryGetValue(lineId, out var old)
                    ? line with { LineId = old.LineId, Unit = old.ProductId == line.ProductId ? old.Unit : null }
                    : line).ToArray()
        };
        if (_lastSaved is not null && !await PersistAsync(candidate))
            return;
        _needsReload = false;
        _baseline = candidate;
        LoadFields(candidate);
        _savedRevision = _revision;
        if (StillOnline(session))
            Message = "Đã tải phiên bản hiện tại trên máy chủ.";
    }) : Task.CompletedTask;

    private static bool SamePostedTime(string? original, string? current) =>
        DateTimeOffset.TryParse(original, CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) &&
        DateTimeOffset.TryParse(current, CultureInfo.InvariantCulture, DateTimeStyles.None, out var second) && first == second;

    private async Task<bool> PersistAsync(ReceiptEdit snapshot)
    {
        if (!await _drafts.TrySaveAsync(Scope, Key, _lastSaved, snapshot, _lifetime.Token))
        {
            Message = "Nháp đã thay đổi ở cửa sổ khác. Hãy mở lại nháp cục bộ.";
            return false;
        }
        _lastSaved = snapshot;
        return true;
    }

    private void Adopt(ReceiptEdit? saved)
    {
        if (saved is null)
            return;
        _baseline = _lastSaved = saved;
        LoadFields(saved);
        _savedRevision = _revision;
    }

    [RelayCommand(CanExecute = nameof(CanLookup))]
    private Task LookupWarehousesAsync() => LookupAsync(CatalogKind.Warehouses, WarehouseSearch, Warehouses);

    [RelayCommand(CanExecute = nameof(CanLookup))]
    private Task LookupEmployeesAsync() => LookupAsync(CatalogKind.Employees, EmployeeSearch, Employees);

    private Task LookupAsync(CatalogKind kind, string search, ObservableCollection<CatalogLookup> destination) =>
        RunOnlineAsync(async (session, cancellation) =>
        {
            var query = new LookupQuery(string.IsNullOrWhiteSpace(search) ? null : search.Trim());
            var results = await ReadAsync(session, () => _reads.LookupAsync(kind, query, cancellation));
            destination.Clear();
            foreach (var item in results.Where(item => item.IsActive))
                destination.Add(item);
        });

    private async Task RunOnlineAsync(Func<SessionSnapshot, CancellationToken, Task> action)
    {
        if (Busy || !IsOnline || _session.Current is not { } session)
            return;
        Busy = true;
        try
        {
            await action(session, _lifetime.Token);
        }
        catch (Exception error) when (IsStorageFailure(error) || error is ClientApiException or OperationCanceledException or ArgumentException)
        {
            if (StillOnline(session))
                Message = "Không thể hoàn tất yêu cầu. Kiểm tra kết nối và trạng thái đối soát.";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task<T> ReadAsync<T>(SessionSnapshot session, Func<Task<T>> read)
    {
        Task<T>? task = null;
        if (!StillOnline(session) || !_session.TryRunIfCurrent(session, () => task = read()))
            throw new OperationCanceledException();
        T result = await task!;
        if (!StillOnline(session))
            throw new OperationCanceledException();
        return result;
    }

    private bool TryCommitGrid()
    {
        if (CommitGridEdit?.Invoke() != false)
            return true;
        Message = "Hoàn tất ô đang nhập trước khi gửi lên máy chủ.";
        return false;
    }

    private bool StillOnline(SessionSnapshot session) => IsOnline && _generation == session.Generation;
    private bool CanSaveLocal() => CanEdit;
    private bool NeedsServerReview => _needsReload || _baseline.NeedsServerReview;
    private bool CanSubmit() => CanEdit && IsOnline && !NeedsServerReview;
    private bool CanPost() => CanSubmit() && ServerId.HasValue && !HasChanges;
    private bool CanCheck() => IsOnline && !Busy && HasPending;
    private bool CanConfirm() => CanCheck() && _reviewed?.Certificate is not null;
    private bool CanLookup() => CanEdit && IsOnline;

    private ReceiptEdit Snapshot() => _baseline with
    {
        ReceiptDate = ReceiptDate is { } date ? DateOnly.FromDateTime(date.Date) : null,
        WarehouseId = WarehouseId,
        WarehouseDisplay = _warehouseDisplay,
        EmployeeId = EmployeeId,
        EmployeeDisplay = _employeeDisplay,
        Note = Note,
        Lines = Lines.Select(row => row.Raw).ToArray()
    };

    private void LoadFields(ReceiptEdit edit)
    {
        ReceiptDate = edit.ReceiptDate is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
        WarehouseId = edit.WarehouseId;
        EmployeeId = edit.EmployeeId;
        Note = edit.Note;
        _warehouseDisplay = edit.WarehouseDisplay;
        _employeeDisplay = edit.EmployeeDisplay;
        WarehouseChoice = EmployeeChoice = null;
        foreach (var line in Lines)
            line.PropertyChanged -= LineChanged;
        Lines.Clear();
        foreach (var line in edit.Lines)
            AddRow(line);
    }

    private void AddRow(ReceiptRawLine raw)
    {
        var row = new ReceiptLineViewModel(raw, CultureInfo.GetCultureInfo(_baseline.CultureName));
        row.PropertyChanged += LineChanged;
        Lines.Add(row);
    }

    private void LineChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ReceiptLineViewModel.Raw))
            Changed();
    }

    private void ShowErrors(IReadOnlyList<ReceiptFieldError> errors)
    {
        _needsReload |= errors.Any(error => error.Code is "GoodsReceipt.ConcurrencyConflict"
            or "GoodsReceipt.AlreadyPosted" or "GoodsReceipt.DraftRequired");
        var ids = Lines.Select(line => line.LineId).ToArray();
        ValidationMessage = string.Join(Environment.NewLine, errors.Select(error =>
        {
            int row = error.LineId is { } id ? Array.IndexOf(ids, id) + 1 : 0;
            var field = error.Field switch
            {
                "receiptDate" => "Ngày nhập",
                "warehouseId" => "Kho",
                "employeeId" => "Nhân viên",
                "productId" => "Sản phẩm",
                "quantity" => "Số lượng",
                "unitCost" => "Đơn giá vốn",
                _ => error.Field
            };
            var problem = error.Code switch
            {
                "GoodsReceipt.DuplicateProduct" => "Sản phẩm đã có trên phiếu.",
                "GoodsReceipt.ValuationOutOfRange" =>
                    "Giá trị phiếu hoặc tồn kho sau khi nhập vượt giới hạn. Kiểm tra số lượng và đơn giá vốn.",
                "GoodsReceipt.ConcurrencyConflict" or "GoodsReceipt.AlreadyPosted" or "GoodsReceipt.DraftRequired"
                    or "GoodsReceipt.ServerReviewRequired" =>
                    "Phiếu trên máy chủ đã thay đổi. Hãy mở lại bản máy chủ.",
                "MissingPermission" or "Auth.Forbidden" or "Forbidden" => "Tài khoản thiếu quyền thực hiện thao tác.",
                "Validation.Required" => "Cần điền trường này.",
                "Validation.LineCount" => "Phiếu cần từ 1 đến 200 dòng.",
                "Validation.PrecisionScale" => "Giá trị không hợp lệ. Chỉ dùng tối đa 4 chữ số thập phân.",
                _ => error.Code
            };
            return string.Join(" · ", new[] { row > 0 ? $"Dòng {row}" : null, field, problem }
                .Where(part => !string.IsNullOrEmpty(part)));
        }));
    }

    private void Changed()
    {
        _revision++;
        ValidationMessage = "";
        NotifyState();
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsPosted));
        OnPropertyChanged(nameof(IsOnline));
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(CanReload));
        OnPropertyChanged(nameof(LocalState));
        OnPropertyChanged(nameof(ServerState));
        OnPropertyChanged(nameof(PreviewTotal));
        OnPropertyChanged(nameof(Decision));
        OnPropertyChanged(nameof(WarehouseLabel));
        OnPropertyChanged(nameof(EmployeeLabel));
        SaveDraftCommand.NotifyCanExecuteChanged();
        SubmitCommand.NotifyCanExecuteChanged();
        PostCommand.NotifyCanExecuteChanged();
        CheckCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        LookupWarehousesCommand.NotifyCanExecuteChanged();
        LookupEmployeesCommand.NotifyCanExecuteChanged();
    }

    partial void OnReceiptDateChanged(DateTimeOffset? value) => Changed();
    partial void OnWarehouseIdChanged(int? value) => Changed();
    partial void OnEmployeeIdChanged(int? value) => Changed();
    partial void OnNoteChanged(string? value) => Changed();
    partial void OnBusyChanged(bool value) => NotifyState();
    partial void OnWarehouseChoiceChanged(CatalogLookup? value)
    {
        if (value is not null)
        {
            _warehouseDisplay = $"{value.Code} - {value.Name}";
            WarehouseId = value.Id;
            OnPropertyChanged(nameof(WarehouseLabel));
        }
    }

    partial void OnEmployeeChoiceChanged(CatalogLookup? value)
    {
        if (value is not null)
        {
            _employeeDisplay = $"{value.Code} - {value.Name}";
            EmployeeId = value.Id;
            OnPropertyChanged(nameof(EmployeeLabel));
        }
    }

    internal static bool IsStorageFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ResetProductLookup?.Invoke();
        foreach (var line in Lines)
            line.PropertyChanged -= LineChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
