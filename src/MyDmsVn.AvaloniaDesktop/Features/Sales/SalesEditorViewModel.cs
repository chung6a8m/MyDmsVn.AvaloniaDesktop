using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed partial class SalesEditorViewModel : ObservableObject, IDisposable, IProductReader
{
    private readonly ISessionClient _session;
    private readonly IReadApi _reads;
    private readonly SalesDraftService _writes;
    private readonly SalesPostService _posts;
    private readonly SalesDrafts _drafts;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly WriteSettlementHandoff _settlement = new();
    private SalesEdit _baseline;
    private SalesEdit? _lastSaved;
    private long? _generation;
    private int _revision;
    private int _savedRevision;
    private RecoveryCheck? _reviewed;
    private bool _needsReload;
    private bool _disposed;
    private string? _customerDisplay;
    private string? _warehouseDisplay;
    private string? _employeeDisplay;

    [ObservableProperty] private DateTimeOffset? _saleDate;
    [ObservableProperty] private int? _customerId;
    [ObservableProperty] private int? _warehouseId;
    [ObservableProperty] private int? _employeeId;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _validationMessage = "";
    [ObservableProperty] private decimal? _serverTotal;
    [ObservableProperty] private decimal? _serverCost;
    [ObservableProperty] private decimal? _serverGrossProfit;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _readOnly;
    [ObservableProperty] private CatalogLookup? _customerChoice;
    [ObservableProperty] private CatalogLookup? _warehouseChoice;
    [ObservableProperty] private CatalogLookup? _employeeChoice;
    [ObservableProperty] private string _customerSearch = "";
    [ObservableProperty] private string _warehouseSearch = "";
    [ObservableProperty] private string _employeeSearch = "";

    public SalesEditorViewModel(ISessionClient session, IReadApi reads, SalesDraftService writes, SalesPostService posts,
        SalesDrafts drafts, DraftScope scope, string key, SalesEdit edit, bool readOnly, bool isNew, bool hasExistingDraft,
        decimal? serverTotal, decimal? serverCost = null, decimal? serverGrossProfit = null)
    {
        _session = session;
        _reads = reads;
        _writes = writes;
        _posts = posts;
        _drafts = drafts;
        Scope = scope;
        Key = key;
        _lastSaved = hasExistingDraft ? edit : null;
        _baseline = edit;
        _readOnly = readOnly || edit.IsPosted;
        _serverTotal = serverTotal;
        _serverCost = serverCost;
        _serverGrossProfit = serverGrossProfit;
        LoadFields(edit);
        _savedRevision = _revision;
        if (isNew)
            _revision++;
    }

    public ObservableCollection<SalesLineViewModel> Lines { get; } = [];
    public ObservableCollection<CatalogLookup> Customers { get; } = [];
    public ObservableCollection<CatalogLookup> Warehouses { get; } = [];
    public ObservableCollection<CatalogLookup> Employees { get; } = [];
    public DraftScope Scope { get; }
    public string Key { get; }
    public long? ServerId => _baseline.SaleId;
    public string Title => _baseline.SaleNumber ?? "Phiếu bán mới";
    public bool HasChanges => _revision != _savedRevision;
    public bool CanEdit => !ReadOnly && !_posting && !HasPendingPost;
    public bool IsPosted => _baseline.IsPosted || _committedPost is not null;
    public bool IsOnline => _generation.HasValue && _session.Current?.Generation == _generation;
    public bool HasPending => _baseline.PendingIdentity is not null;
    public string LocalState => HasChanges ? "Có thay đổi chưa lưu cục bộ" : "Không có thay đổi cục bộ chưa lưu";
    public string ServerState => IsPosted ? "Đã ghi sổ · chỉ đọc"
        : ReadOnly ? "Phiếu máy chủ · chỉ đọc"
        : HasPendingPost ? "Ghi sổ đang chờ đối soát"
        : HasPending ? "Yêu cầu máy chủ đang chờ đối soát"
        : ServerId.HasValue ? "Có phiên bản nháp trên máy chủ" : "Phiếu mới cục bộ";
    public decimal? PreviewTotal => Snapshot().PreviewTotal;
    public string Decision => _reviewed?.Certificate is { } certificate
        ? $"Chưa thực hiện · Quyết định {certificate.DecisionId} · Hồ sơ {certificate.CaseId}" : "";
    public string CustomerLabel => CustomerId is { } id ? _customerDisplay ?? $"ID {id}" : "Chưa chọn";
    public string WarehouseLabel => WarehouseId is { } id ? _warehouseDisplay ?? $"ID {id}" : "Chưa chọn";
    public string EmployeeLabel => EmployeeId is { } id ? _employeeDisplay ?? $"ID {id}" : "Chưa chọn";

    internal Func<bool>? CommitGridEdit { get; set; }
    internal Action? ResetProductLookup { get; set; }

    async Task<ReadPage<Product>> IProductReader.ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken)
    {
        if (!CanEdit || _session.Current is not { } session || !StillOnline(session))
            throw new ClientApiException(ApiFailure.NoSession);
        var results = await ReadAsync(session, () => _reads.ListProductsAsync(query, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (!StillOnline(session))
            throw new OperationCanceledException();
        return results;
    }

    internal void SetOnline(long? generation)
    {
        if (_generation == generation)
            return;
        _generation = generation;
        _reviewed = null;
        _committedPost = null;
        ResetProductLookup?.Invoke();
        Customers.Clear();
        Warehouses.Clear();
        Employees.Clear();
        NotifyState();
    }

    public void AddLine()
    {
        if (!CanEdit || Lines.Count >= 200)
            return;
        AddRow(new SalesRawLine(Guid.NewGuid(), null, null, null, null, null, "1", "0", false));
        Changed();
    }

    public void RemoveLine(SalesLineViewModel? line)
    {
        if (!CanEdit || line is null || !Lines.Remove(line))
            return;
        line.PropertyChanged -= LineChanged;
        Changed();
    }

    public bool MoveLine(SalesLineViewModel? line, int offset)
    {
        if (!CanEdit || line is null)
            return false;
        int from = Lines.IndexOf(line);
        int to = from + offset;
        if (from < 0 || to < 0 || to >= Lines.Count)
            return false;
        Lines.Move(from, to);
        Changed();
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanSaveLocal))]
    private Task SaveDraftAsync() => SaveLocalAsync();

    public async Task<bool> SaveLocalAsync()
    {
        if (Busy || _disposed)
            return false;
        if (!HasChanges)
            return true;
        Busy = true;
        try
        {
            return await PersistAsync();
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task<bool> PersistAsync()
    {
        int revision = _revision;
        try
        {
            var snapshot = Snapshot();
            if (!await _drafts.TrySaveAsync(Scope, Key, _lastSaved, snapshot, _lifetime.Token))
            {
                Message = "Nháp đã thay đổi ở cửa sổ khác. Nội dung đang nhập vẫn mở.";
                return false;
            }
            _lastSaved = snapshot;
            _savedRevision = revision;
            Message = "Đã lưu nháp trên máy này.";
            NotifyState();
            return !HasChanges;
        }
        catch (Exception error) when (IsStorageFailure(error) || error is OperationCanceledException or ArgumentException)
        {
            Message = "Không lưu được nháp cục bộ. Nội dung vẫn đang mở.";
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private Task SubmitAsync() => RunOnlineAsync(async (session, cancellation) =>
    {
        if (CommitGridEdit is not null && !CommitGridEdit())
        {
            Message = "Hoàn tất ô đang nhập trước khi lưu lên máy chủ.";
            return;
        }
        var snapshot = Snapshot();
        var errors = snapshot.Validate(out var submitted);
        ShowErrors(errors);
        if (submitted is null || errors.Count != 0)
            return;

        int submittedRevision = _revision;
        SalesEdit? staged = null;
        var expected = _lastSaved;
        var reservation = new WriteReservation();
        var result = await _writes.SubmitAsync(session, submitted, cancellation, reservation, _settlement,
            async (identity, token) =>
            {
                var candidate = snapshot with
                {
                    PendingIdentity = identity,
                    PendingSubmission = submitted,
                };
                if (!await _drafts.TrySaveAsync(Scope, Key, expected, candidate, token).ConfigureAwait(false))
                    throw new IOException("The local Sales draft changed in another process.");
                staged = candidate;
            });

        if (staged is not null)
        {
            _lastSaved = staged;
            _baseline = _baseline with { PendingIdentity = staged.PendingIdentity, PendingSubmission = submitted };
            _savedRevision = submittedRevision;
        }
        // A definite pre-dispatch failure can remove only the correlation written by this attempt.
        if (staged is not null && reservation.ReservedOperationId is null &&
            result.Recovery.Status is RecoveryStatus.AdmissionRejected or RecoveryStatus.PendingUnknown)
        {
            _baseline = _baseline with { PendingIdentity = null, PendingSubmission = null };
            Changed();
            await PersistAsync();
        }

        if (!StillOnline(session))
        {
            NotifyState();
            return;
        }

        var current = Snapshot();
        var submittedLines = snapshot.Lines.ToDictionary(line => line.LineId);
        var currentLines = current.Lines.ToDictionary(line => line.LineId);
        ShowErrors(result.Errors.Where(error => error.LineId is { } lineId
            ? submittedLines.TryGetValue(lineId, out var sent) &&
                currentLines.TryGetValue(lineId, out var live) && live == sent
            : _revision == submittedRevision || error.Field switch
            {
                "saleDate" => snapshot.SaleDate == current.SaleDate,
                "customerId" => snapshot.CustomerId == current.CustomerId,
                "warehouseId" => snapshot.WarehouseId == current.WarehouseId,
                "employeeId" => snapshot.EmployeeId == current.EmployeeId,
                "note" => snapshot.Note == current.Note,
                _ => false,
            }).ToArray());
        if (result.Errors.Any(error => error.Code == "SalesReceipt.ConcurrencyConflict"))
            _needsReload = true;
        await ApplyRecoveryAsync(session, result.Recovery);
    });

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckAsync() => RunOnlineAsync(async (session, cancellation) =>
    {
        if (_baseline.PendingIdentity is not { } identity)
            return;
        if (HasPendingPost)
        {
            if (_baseline.OriginalVersion is not { } originalVersion)
                return;
            var post = _committedPost ?? await _posts.CheckAsync(session, identity, originalVersion, cancellation, _settlement);
            if (StillOnline(session))
                await ApplyPostRecoveryAsync(session, post, cancellation);
            return;
        }
        if (_baseline.PendingSubmission is not { } submission)
            return;
        var result = await _writes.CheckAsync(session, identity, submission, cancellation, _settlement);
        if (StillOnline(session))
            await ApplyRecoveryAsync(session, result);
    });

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => RunOnlineAsync(async (session, cancellation) =>
    {
        if (_baseline.PendingIdentity is not { } identity || _reviewed is not { } reviewed)
            return;
        if (HasPendingPost)
        {
            if (_baseline.OriginalVersion is not { } originalVersion)
                return;
            var post = await _posts.ConfirmNotExecutedAsync(session, identity, originalVersion, reviewed, cancellation, _settlement);
            if (StillOnline(session))
                await ApplyPostRecoveryAsync(session, post, cancellation);
            return;
        }
        var result = await _writes.ConfirmNotExecutedAsync(session, identity, reviewed, cancellation, _settlement);
        if (StillOnline(session))
            await ApplyRecoveryAsync(session, result);
    });

    private async Task ApplyRecoveryAsync(SessionSnapshot session, RecoveryCheck result)
    {
        _reviewed = result.Status == RecoveryStatus.CertifiedNotExecuted ? result : null;
        if (result.Status == RecoveryStatus.Committed && _baseline.PendingSubmission is { } submitted &&
            _baseline.PendingIdentity?.OperationId == result.OperationId && result.Sale is { } sale &&
            SalesEdit.ApplyCommitted(Snapshot(), submitted, sale) is { } accepted)
        {
            _baseline = accepted;
            ServerTotal = sale.TotalAmount;
            // Keep live edit controls and cursor in place. The baseline carries server line IDs.
            Changed();
            if (await PersistAsync())
            {
                _settlement.Acknowledge(session, result);
                Message = $"Đã lưu nháp máy chủ {sale.SaleNumber}.";
            }
        }
        else if (result.Status == RecoveryStatus.ClearedForNewIntent &&
            _baseline.PendingIdentity?.OperationId == result.OperationId)
        {
            _baseline = _baseline with { PendingIdentity = null, PendingSubmission = null };
            _needsReload = ServerId.HasValue;
            Changed();
            if (await PersistAsync())
            {
                _settlement.Acknowledge(session, result);
                Message = _needsReload
                    ? "Đã xác nhận yêu cầu cũ chưa thực hiện. Mở lại bản máy chủ trước lần lưu mới."
                    : "Đã xác nhận yêu cầu cũ chưa thực hiện. Có thể chủ động lưu lại nháp.";
            }
        }
        else
        {

            Message = result.Status switch
            {
                RecoveryStatus.CertifiedNotExecuted => "Kiểm tra quyết định trước khi kết thúc yêu cầu cũ.",

                RecoveryStatus.AdmissionRejected when _needsReload => "Phiếu đã thay đổi trên máy chủ. Hãy mở lại bản máy chủ.",
                RecoveryStatus.AdmissionRejected => "Phiên hiện tại không được phép lưu phiếu này.",
                RecoveryStatus.StorageUnavailable => "Không thể ghi hoặc đọc kho nháp và nhật ký thao tác.",
                _ => "Chưa xác nhận được kết quả. Kiểm tra yêu cầu đang chờ trước lần lưu tiếp theo."
            };
        }
        NotifyState();
    }

    internal async Task ReloadServerAsync()
    {
        if (!CanReload)
            return;
        await RunOnlineAsync(async (session, cancellation) =>
        {
            if (ServerId is not { } id)
                return;
            int revision = _revision;
            var detail = await ReadAsync(session, () => _reads.GetSaleAsync(id, cancellation));
            if (!StillOnline(session))
                return;
            if (revision != _revision)
            {
                Message = "Nội dung đã thay đổi trong khi đọc. Hãy xác nhận lại nếu muốn mở bản máy chủ.";
                return;
            }
            if (_baseline.IsPosted &&
                (detail.SaleId != id || detail.Status != DocumentStatus.Posted || detail.Version != _baseline.OriginalVersion))
            {
                Message = "Chi tiết máy chủ không khớp với phiên bản phiếu đã ghi sổ. Phiếu vẫn ở chế độ chỉ đọc.";
                return;
            }
            _baseline = SalesEdit.FromServer(detail, CultureInfo.GetCultureInfo(_baseline.CultureName));
            _needsReload = false;
            ReadOnly = detail.Status != DocumentStatus.Draft;
            SetServerAmounts(detail);
            LoadFields(_baseline);
            ValidationMessage = "";
            Changed();
            await PersistAsync();
        });
    }

    [RelayCommand(CanExecute = nameof(CanLookup))]
    private Task LookupCustomersAsync() => LookupAsync(CatalogKind.Customers, CustomerSearch, Customers);
    [RelayCommand(CanExecute = nameof(CanLookup))]
    private Task LookupWarehousesAsync() => LookupAsync(CatalogKind.Warehouses, WarehouseSearch, Warehouses);
    [RelayCommand(CanExecute = nameof(CanLookup))]
    private Task LookupEmployeesAsync() => LookupAsync(CatalogKind.Employees, EmployeeSearch, Employees);

    private Task LookupAsync(CatalogKind kind, string search, ObservableCollection<CatalogLookup> destination) =>
        RunOnlineAsync(async (session, cancellation) =>
        {
            var results = await ReadAsync(session, () =>
                _reads.LookupAsync(kind, new LookupQuery(string.IsNullOrWhiteSpace(search) ? null : search.Trim()), cancellation));
            if (!StillOnline(session))
                return;
            destination.Clear();
            foreach (var item in results)
                destination.Add(item);
        });

    private async Task RunOnlineAsync(Func<SessionSnapshot, CancellationToken, Task> action)
    {
        if (Busy || _disposed || !IsOnline || _session.Current is not { } session)
            return;
        Busy = true;
        try
        {
            await action(session, _lifetime.Token);
        }
        catch (Exception error) when (error is ClientApiException or OperationCanceledException or ArgumentException ||
            IsStorageFailure(error))
        {
            if (StillOnline(session))
                Message = "Không thể hoàn tất yêu cầu. Kiểm tra kết nối và trạng thái đối soát.";
        }
        finally
        {
            Busy = false;
        }
    }

    private Task<T> ReadAsync<T>(SessionSnapshot session, Func<Task<T>> read)
    {
        Task<T>? task = null;
        if (!_session.TryRunIfCurrent(session, () => task = read()))
            throw new OperationCanceledException();
        return task!;
    }

    private bool StillOnline(SessionSnapshot session) => !_disposed && IsOnline && _generation == session.Generation;
    private bool CanSaveLocal() => CanEdit && !Busy && HasChanges;
    private bool CanSubmit() => CanEdit && IsOnline && !Busy && !HasPending && !_needsReload;
    private bool CanCheck() => IsOnline && !Busy && HasPending;
    private bool CanConfirm() => CanCheck() && _reviewed?.Certificate is not null;
    private bool CanLookup() => CanEdit && IsOnline && !Busy;
    public bool CanReload => IsOnline && !Busy && !HasPending && ServerId.HasValue;

    private SalesEdit Snapshot()
    {
        var serverLines = _baseline.Lines.ToDictionary(line => line.LineId);
        return _baseline with
        {
            SaleDate = SaleDate is { } date ? DateOnly.FromDateTime(date.Date) : null,
            CustomerId = CustomerId,
            WarehouseId = WarehouseId,
            EmployeeId = EmployeeId,
            Note = Note,
            CustomerDisplay = _customerDisplay,
            WarehouseDisplay = _warehouseDisplay,
            EmployeeDisplay = _employeeDisplay,
            Lines = Lines.Select(row => serverLines.TryGetValue(row.Raw.LineId, out var baseline)
                ? row.Raw with { SaleLineId = baseline.SaleLineId } : row.Raw).ToArray(),
        };
    }

    private void LoadFields(SalesEdit edit)
    {
        SaleDate = edit.SaleDate is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue)) : null;
        CustomerId = edit.CustomerId;
        WarehouseId = edit.WarehouseId;
        EmployeeId = edit.EmployeeId;
        Note = edit.Note;
        _customerDisplay = edit.CustomerDisplay;
        _warehouseDisplay = edit.WarehouseDisplay;
        _employeeDisplay = edit.EmployeeDisplay;
        CustomerChoice = WarehouseChoice = EmployeeChoice = null;
        foreach (var line in Lines)
            line.PropertyChanged -= LineChanged;
        Lines.Clear();
        foreach (var line in edit.Lines)
            AddRow(line);
    }

    private void AddRow(SalesRawLine raw)
    {
        var row = new SalesLineViewModel(raw, CultureInfo.GetCultureInfo(_baseline.CultureName));
        row.PropertyChanged += LineChanged;
        Lines.Add(row);
    }

    private void LineChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SalesLineViewModel.Raw))
            Changed();
    }

    private void ShowErrors(IReadOnlyList<SalesFieldError> errors)
    {
        var ids = Lines.Select(line => line.Raw.LineId).ToArray();
        ValidationMessage = string.Join(Environment.NewLine, errors.Select(error =>
        {
            int row = error.LineId is { } id ? Array.IndexOf(ids, id) + 1 : 0;
            return row > 0 ? $"Dòng {row} · {error.Field} · {error.Code}" : $"{error.Field} · {error.Code}";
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
        OnPropertyChanged(nameof(HasPendingPost));
        OnPropertyChanged(nameof(PostOperation));
        OnPropertyChanged(nameof(IsOnline));
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(LocalState));
        OnPropertyChanged(nameof(ServerState));
        OnPropertyChanged(nameof(PreviewTotal));
        OnPropertyChanged(nameof(Decision));
        OnPropertyChanged(nameof(CanReload));
        OnPropertyChanged(nameof(CustomerLabel));
        OnPropertyChanged(nameof(WarehouseLabel));
        OnPropertyChanged(nameof(EmployeeLabel));
        SaveDraftCommand.NotifyCanExecuteChanged();
        SubmitCommand.NotifyCanExecuteChanged();
        PostCommand.NotifyCanExecuteChanged();
        CheckCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        LookupCustomersCommand.NotifyCanExecuteChanged();
        LookupWarehousesCommand.NotifyCanExecuteChanged();
        LookupEmployeesCommand.NotifyCanExecuteChanged();
    }

    partial void OnSaleDateChanged(DateTimeOffset? value) => Changed();
    partial void OnCustomerIdChanged(int? value) => Changed();
    partial void OnWarehouseIdChanged(int? value) => Changed();
    partial void OnEmployeeIdChanged(int? value) => Changed();
    partial void OnNoteChanged(string? value) => Changed();
    partial void OnBusyChanged(bool value) => NotifyState();
    partial void OnReadOnlyChanged(bool value) => NotifyState();
    partial void OnCustomerChoiceChanged(CatalogLookup? value)
    {
        if (value is not null)
        {
            _customerDisplay = value.Name;
            CustomerId = value.Id;
            OnPropertyChanged(nameof(CustomerLabel));
        }
    }
    partial void OnWarehouseChoiceChanged(CatalogLookup? value)
    {
        if (value is not null)
        {
            _warehouseDisplay = value.Name;
            WarehouseId = value.Id;
            OnPropertyChanged(nameof(WarehouseLabel));
        }
    }
    partial void OnEmployeeChoiceChanged(CatalogLookup? value)
    {
        if (value is not null)
        {
            _employeeDisplay = value.Name;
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
