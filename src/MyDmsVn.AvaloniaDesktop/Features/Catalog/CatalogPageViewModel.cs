using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Catalog;

internal sealed partial class CatalogPageViewModel : ObservableObject, IDisposable
{
    private static readonly CatalogWriteAvailability Unverified = new(WriteCapabilityAssessment.UnverifiedContext,
        WriteCapabilityAssessment.UnverifiedContext, WriteCapabilityAssessment.UnverifiedContext);

    private readonly ISessionClient _session;
    private readonly IReadApi _reads;
    private readonly ICatalogMaintenance _maintenance;
    private readonly SavedCatalogLookup _savedLookup;
    private readonly WriteSettlementHandoff _settlements = new();
    private readonly Dictionary<(ConnectionProfile, int), SavedEditor> _editors = [];
    private readonly Dictionary<(ConnectionProfile, int), List<int>> _readbacks = [];
    private SessionSnapshot? _current;
    private long? _activated;
    private CancellationTokenSource? _listing;
    private CancellationTokenSource? _operation;
    private CatalogQuery? _query;
    private long _totalCount;
    private bool _disposed;
    private bool _needsReview;
    private bool _recoveryHold;
    private Submission? _submission;
    private RecoveryCheck? _decision;
    private CatalogWriteAvailability _availability = Unverified;

    [ObservableProperty] private string? _search;
    [ObservableProperty] private bool _includeInactive;
    [ObservableProperty] private string _listMessage = "";
    [ObservableProperty] private IReadOnlyList<IManagedCatalogRow> _rows = [];
    [ObservableProperty] private IManagedCatalogRow? _selectedRow;
    [ObservableProperty] private IManagedCatalogRow? _original;
    [ObservableProperty] private IManagedCatalogRow? _currentServerRow;
    [ObservableProperty] private CatalogEdit? _submitted;
    [ObservableProperty] private IReadOnlyList<string> _errors = [];
    [ObservableProperty] private bool _hasEditor;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string? _code;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _address;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _taxCode;
    [ObservableProperty] private string? _userId;
    [ObservableProperty] private string _availabilityMessage = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private IManagedCatalogRow? _recoveredRow;
    [ObservableProperty] private string? _referenceId;
    [ObservableProperty] private string _referenceMessage = "";

    public CatalogPageViewModel(CatalogKind kind, ISessionClient session, IReadApi reads, ICatalogMaintenance maintenance)
    {
        Kind = kind;
        _session = session;
        _reads = reads;
        _maintenance = maintenance;
        _savedLookup = new SavedCatalogLookup(session, reads);
        _current = session.Current;
        session.Changed += OnSessionChanged;
    }

    public CatalogKind Kind { get; }
    public string Title => Kind switch
    {
        CatalogKind.Customers => "Khách hàng",
        CatalogKind.Warehouses => "Kho",
        CatalogKind.Employees => "Nhân viên",
        _ => throw new InvalidOperationException("Unsupported catalog page.")
    };

    public bool ShowAddress => Kind is CatalogKind.Customers or CatalogKind.Warehouses;
    public bool ShowPhone => Kind is CatalogKind.Customers or CatalogKind.Employees;
    public bool ShowTaxCode => Kind == CatalogKind.Customers;
    public bool ShowUserId => Kind == CatalogKind.Employees;
    public bool Connected => _current is not null;
    public bool HasUnsavedChanges => HasEditor && !Fields.Equals(Values.From(Original));
    public bool HasChanges => HasUnsavedChanges || _editors.Values.Any(editor => editor.Dirty);
    public bool CanEdit => Ready() && HasEditor && CanStartWrite() && (Original is null
        ? Supported(_availability.Create)
        : Original.RowVersion is not null && Supported(_availability.Update));
    public bool Existing => Original is not null;
    public bool HasSubmitted => Submitted is not null;
    public bool HasComparison => CurrentServerRow is not null;
    public bool HasRecovered => RecoveredRow is not null;
    private int? ReadbackId => _current is { } session && _readbacks.TryGetValue(Scope(session), out var ids)
        ? ids[0] : null;
    public bool NeedsReadback => ReadbackId.HasValue;
    public string RetryReadbackLabel => $"Đọc lại kết quả ID {ReadbackId}";
    public bool NeedsDecision => _decision?.Certificate is not null;
    public string DecisionText => _decision?.Certificate is { } cert
        ? $"{_decision.Kind} · ID {_decision.TargetId}\nQuyết định {cert.DecisionId} · Hồ sơ {cert.CaseId} · {cert.DecidedAtUtc}"
        : "";
    public string SubmittedText => Submitted is { } edit ? DescribeEdit(edit) : "";
    public string ComparisonText => CurrentServerRow is { } row ? DescribeRow(row) : "";
    public string RecoveredText => RecoveredRow is { } row ? DescribeRow(row) : "";
    public string ActiveStatus => Original?.IsActive == true ? "Đang sử dụng" : "Ngừng sử dụng";
    public string ToggleLabel => Original?.IsActive == true ? "Ngừng sử dụng" : "Đưa vào sử dụng";

    private Values Fields => new(Code ?? "", Name ?? "", Address ?? "", Phone ?? "", TaxCode ?? "", UserId ?? "");

    public void Activate()
    {
        if (!Connected || _current?.Generation == _activated)
            return;
        _activated = _current?.Generation;
        _ = SearchAsync();
        _ = RefreshAvailabilityAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true, CanExecute = nameof(CanRead))]
    private Task SearchAsync() => ListAsync(new CatalogQuery(Clean(Search), IncludeInactive: IncludeInactive));

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private Task PreviousAsync() => CanPrevious() && _query is { } query
        ? ListAsync(query with { PageNumber = query.PageNumber - 1 }) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanNext))]
    private Task NextAsync() => CanNext() && _query is { } query
        ? ListAsync(query with { PageNumber = query.PageNumber + 1 }) : Task.CompletedTask;

    private bool CanPrevious() => CanRead() && _listing is null && _query?.PageNumber > 1;
    private bool CanNext() => CanRead() && _listing is null && _query is { PageNumber: < int.MaxValue } query
        && (long)query.PageNumber * query.PageSize < _totalCount;

    private async Task ListAsync(CatalogQuery query)
    {
        if (!CanRead() || _current is not { } session)
            return;
        ClearList();
        using var request = new CancellationTokenSource();
        _listing = request;
        ListMessage = "Đang tải danh sách…";
        try
        {
            var page = await ForSession(session, () => ListRowsAsync(query, request.Token));
            if (ReferenceEquals(_listing, request) && IsCurrent(session))
            {
                _query = query;
                _totalCount = page.TotalCount;
                Rows = page.Items;
                ListMessage = Rows.Count == 0 ? "Không tìm thấy kết quả." : $"Trang {query.PageNumber} · {_totalCount} mục";
            }
        }
        catch (ClientApiException error)
        {
            if (ReferenceEquals(_listing, request) && IsCurrent(session))
                ListMessage = DescribeFailure(error);
        }
        catch (ArgumentException)
        {
            if (ReferenceEquals(_listing, request) && IsCurrent(session))
                ListMessage = "Từ khóa tìm kiếm không hợp lệ.";
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_listing, request))
            {
                _listing = null;
                NotifyPagination();
            }
        }
    }

    private async Task<ReadPage<IManagedCatalogRow>> ListRowsAsync(CatalogQuery query, CancellationToken token) =>
        Kind switch
        {
            CatalogKind.Customers => Project(await _reads.ListCustomersAsync(query, token)),
            CatalogKind.Warehouses => Project(await _reads.ListWarehousesAsync(query, token)),
            CatalogKind.Employees => Project(await _reads.ListEmployeesAsync(query, token)),
            _ => throw new InvalidOperationException("Unsupported catalog page.")
        };

    private static ReadPage<IManagedCatalogRow> Project<T>(ReadPage<T> page) where T : class, IManagedCatalogRow =>
        new(page.Items, page.PageNumber, page.PageSize, page.TotalCount);

    private async Task<IManagedCatalogRow> ReadRowAsync(int id, CancellationToken token) =>
        Kind switch
        {
            CatalogKind.Customers => await _reads.GetCustomerAsync(id, token),
            CatalogKind.Warehouses => await _reads.GetWarehouseAsync(id, token),
            CatalogKind.Employees => await _reads.GetEmployeeAsync(id, token),
            _ => throw new InvalidOperationException("Unsupported catalog page.")
        };

    private void ClearList()
    {
        Cancel(ref _listing);
        _query = null;
        _totalCount = 0;
        SelectedRow = null;
        Rows = [];
        ListMessage = "";
        NotifyPagination();
    }

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task OpenAsync() => CanOpen() && SelectedRow is { } selected
        ? RunAsync(async (session, token) =>
        {
            var row = await ReadDetailAsync(selected.Id, session, token);
            if (IsCurrent(session))
                Display(row);
        })
        : Task.CompletedTask;

    private bool CanOpen() => Ready() && !HasEditor && SelectedRow is not null;

    [RelayCommand(CanExecute = nameof(Ready))]
    private Task ResolveReferenceAsync() => RunAsync(async (session, token) =>
    {
        var rawId = ReferenceId;
        if (!TryId(rawId, out var id))
        {
            ReferenceMessage = "Nhập ID là số nguyên dương.";
            return;
        }
        var reference = await _savedLookup.ResolveAsync(session, Kind, id, token);
        if (!IsCurrent(session) || rawId != ReferenceId)
            return;

        ReferenceMessage = reference.Status switch
        {
            SavedCatalogStatus.Active => $"{reference.Code} · {reference.Name} · Đang sử dụng · ID {reference.Id}",
            SavedCatalogStatus.Inactive => $"{reference.Code} · {reference.Name} · Ngừng sử dụng · ID {reference.Id}",
            SavedCatalogStatus.Missing => $"Không tìm thấy ID {reference.Id}. Mã tham chiếu đã lưu được giữ nguyên.",
            _ => $"Chưa đọc được ID {reference.Id}. Kiểm tra kết nối và quyền đọc."
        };
    });

    private async Task<IManagedCatalogRow> ReadDetailAsync(int id, SessionSnapshot session, CancellationToken token)
    {
        var row = await ForSession(session, () => ReadRowAsync(id, token));
        if (row.Id != id || row.Kind != Kind)
            throw new ClientApiException(ApiFailure.InvalidResponse);
        return row;
    }

    [RelayCommand(CanExecute = nameof(Ready))]
    private Task RefreshAvailabilityAsync() => RunAsync(async (session, token) =>
    {
        _availability = Unverified;
        AvailabilityMessage = "Đang kiểm tra quyền ghi…";
        CatalogWriteAvailability availability;
        try { availability = await _maintenance.GetWriteAvailabilityAsync(session, Kind, token); }
        catch (ClientApiException error)
        {
            if (IsCurrent(session))
                AvailabilityMessage = DescribeFailure(error);
            return;
        }
        if (IsCurrent(session))
        {
            _availability = availability;
            AvailabilityMessage = $"Tạo: {DescribeGrant(availability.Create)} · Sửa: {DescribeGrant(availability.Update)}"
                + $" · Đổi trạng thái: {DescribeGrant(availability.SetActive)}";
        }
    });

    private Task<T> ForSession<T>(SessionSnapshot session, Func<Task<T>> start)
    {
        Task<T>? read = null;
        if (!_session.TryRunIfCurrent(session, () => read = start()))
            throw new OperationCanceledException();
        return read!;
    }

    private bool IsCurrent(SessionSnapshot session) =>
        !_disposed && _current?.Generation == session.Generation && _session.Current?.Generation == session.Generation;

    private bool CanRead() => _current is { } session && IsCurrent(session);
    private bool Ready() => CanRead() && !Busy;
    private static bool Supported(WriteCapabilityAssessment value) => value == WriteCapabilityAssessment.Supported;
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool TryId(string? text, out int id) => int.TryParse(text, out id) && id > 0;

    private static string DescribeFailure(ClientApiException error) => error.Failure switch
    {
        ApiFailure.Forbidden => "Tài khoản thiếu quyền truy cập.",
        ApiFailure.Unauthorized or ApiFailure.NoSession => "Phiên đã hết hiệu lực. Hãy đăng nhập lại.",
        ApiFailure.Network or ApiFailure.Timeout => "Chưa nhận được phản hồi từ máy chủ HTTPS.",
        ApiFailure.InvalidResponse => "Phản hồi không đúng hợp đồng API.",
        _ => error.HttpStatus == 404 ? "Không tìm thấy mục đã chọn." : "Máy chủ từ chối yêu cầu."
    };

    private static string DescribeGrant(WriteCapabilityAssessment value) => value switch
    {
        WriteCapabilityAssessment.Supported => "được phép",
        WriteCapabilityAssessment.MissingPermission => "thiếu quyền",
        WriteCapabilityAssessment.UnsupportedKind => "thiếu loại thao tác",
        WriteCapabilityAssessment.MissingCatalogConcurrency => "thiếu catalog-rowversion-v1",
        WriteCapabilityAssessment.UnsupportedProtocol => "thiếu master-write-v1",
        _ => "chưa xác nhận"
    };

    partial void OnSearchChanged(string? value) => ClearList();
    partial void OnIncludeInactiveChanged(bool value) => ClearList();
    partial void OnReferenceIdChanged(string? value) => ReferenceMessage = "";
    partial void OnSelectedRowChanged(IManagedCatalogRow? value) => OpenCommand.NotifyCanExecuteChanged();

    private void NotifyPagination()
    {
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private static void Cancel(ref CancellationTokenSource? source)
    {
        var previous = source;
        source = null;
        previous?.Cancel();
    }
}
