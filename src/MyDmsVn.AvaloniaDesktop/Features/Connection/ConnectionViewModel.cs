using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Features.Recovery;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Connection;

internal sealed partial class ConnectionViewModel : ObservableObject, IDisposable
{
    private readonly ISessionClient _session;
    private readonly IProductReader _products;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _readCancellation;
    private CatalogQuery? _appliedQuery;
    private ReadPage<Product>? _page;
    private bool _disposed;

    [ObservableProperty]
    private string _profileName = "";

    [ObservableProperty]
    private string _origin = "";

    [ObservableProperty]
    private string _username = "";

    [ObservableProperty]
    private string _connectionMessage = "";

    [ObservableProperty]
    private bool _authenticating;

    [ObservableProperty]
    private bool _hasOfflineDraftScope;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected), nameof(ConnectedOrigin), nameof(ReadPermissions))]
    private SessionSnapshot? _snapshot;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private string _readMessage = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack), nameof(CanGoForward))]
    private bool _reading;

    public ConnectionViewModel(ISessionClient session, IProductReader products, RecoveryViewModel? recovery = null)
    {
        _session = session;
        _products = products;
        Recovery = recovery;
        _session.Changed += OnSessionChanged;
        UpdateSession();
    }

    public RecoveryViewModel? Recovery { get; }
    internal Func<Task<bool>>? PrepareActorChangeAsync { get; set; }
    internal Func<Task<bool>>? LockOfflineDraftsAsync { get; set; }
    internal ISessionClient Session => _session;

    public bool IsConnected => Snapshot is not null;
    public string? ConnectedOrigin => Snapshot?.Profile.Origin.GetLeftPart(UriPartial.Authority);
    public IReadOnlyList<string> ReadPermissions => Snapshot is { } session
        ? [DescribeReadAccess(session, "sales", "Bán hàng"),
           DescribeReadAccess(session, "goods-receipts", "Nhập hàng"),
           DescribeReadAccess(session, "inventory-balances", "Số dư tồn kho"),
           DescribeReadAccess(session, "inventory-stock-card", "Thẻ kho")]
        : [];
    public IReadOnlyList<Product> Products => _page?.Items ?? [];
    public bool CanGoBack => !Reading && _page?.PageNumber > 1;
    public bool CanGoForward => !Reading && _page is { PageNumber: < int.MaxValue } page &&
        (long)page.PageNumber * page.PageSize < page.TotalCount;

    public async Task SignInAsync(string password)
    {
        if (_disposed || Authenticating || IsConnected)
            return;
        if (string.IsNullOrWhiteSpace(Username) || password.Length == 0)
        {
            ConnectionMessage = "Nhập tên đăng nhập và mật khẩu.";
            return;
        }

        ConnectionProfile profile;
        try
        {
            profile = ConnectionProfile.Create(ProfileName, Origin);
        }
        catch (ArgumentException)
        {
            ConnectionMessage = "Nhập tên hồ sơ và địa chỉ máy chủ HTTPS.";
            return;
        }

        Authenticating = true;
        ConnectionMessage = "Đang đăng nhập…";
        try
        {
            if (!await FlushDraftsAsync())
                return;
            var authenticated = await _session.LoginAsync(profile, Username.Trim(), password, _lifetime.Token);
            UpdateSession();
            if (!_disposed && Snapshot?.Generation == authenticated.Generation)
                ConnectionMessage = "Đã đăng nhập.";
        }
        catch (ClientApiException error)
        {
            if (!_disposed)
                ConnectionMessage = error.Failure == ApiFailure.Unauthorized
                    ? "Đăng nhập bị từ chối. Kiểm tra tên đăng nhập và mật khẩu."
                    : DescribeFailure(error.Failure);
        }
        catch (OperationCanceledException)
        {
            if (!_disposed)
                ConnectionMessage = "Đã dừng đăng nhập.";
        }
        finally
        {
            if (!_disposed)
                Authenticating = false;
        }
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        if (_disposed || Authenticating || !IsConnected)
            return;
        ClearRead();
        Authenticating = true;
        ConnectionMessage = "Đang đăng xuất…";
        try
        {
            if (!await FlushDraftsAsync())
                return;
            await _session.LogoutAsync(_lifetime.Token);
            UpdateSession();
            if (!_disposed)
                ConnectionMessage = "Đã đăng xuất.";
        }
        catch (ClientApiException error)
        {
            UpdateSession();
            if (!_disposed)
                ConnectionMessage = DescribeFailure(error.Failure);
        }
        catch (OperationCanceledException)
        {
            if (!_disposed)
                ConnectionMessage = "Đã dừng đăng xuất.";
        }
        finally
        {
            if (!_disposed)
                Authenticating = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SearchAsync() => ReadAsync(new CatalogQuery(string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim()));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PreviousPageAsync() => _appliedQuery is { } query && CanGoBack
        ? ReadAsync(query with { PageNumber = query.PageNumber - 1 })
        : Task.CompletedTask;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task NextPageAsync() => _appliedQuery is { } query && CanGoForward
        ? ReadAsync(query with { PageNumber = query.PageNumber + 1 })
        : Task.CompletedTask;

    [RelayCommand]
    private void CancelRead()
    {
        if (_readCancellation is null)
            return;
        StopRead();
        ReadMessage = "Đã hủy yêu cầu đọc.";
    }

    [RelayCommand]
    private async Task LockLocalDraftsAsync()
    {
        if (_disposed || Authenticating || LockOfflineDraftsAsync is not { } lockDrafts)
            return;
        Authenticating = true;
        try
        {
            var locked = await lockDrafts();
            if (!_disposed)
                ConnectionMessage = ShellText.Get(locked ? "DraftOfflineLocked" : "DraftFinishBeforeActorChange");
        }
        finally
        {
            if (!_disposed)
                Authenticating = false;
        }
    }

    private async Task<bool> FlushDraftsAsync()
    {
        if (PrepareActorChangeAsync is not { } prepare || await prepare())
            return !_disposed;
        if (!_disposed)
            ConnectionMessage = ShellText.Get("DraftFinishBeforeActorChange");
        return false;
    }

    partial void OnSearchTextChanged(string value) => ClearRead();

    public void Deactivate()
    {
        ClearRead();
        Recovery?.Cancel();
        SearchText = "";
    }

    private async Task ReadAsync(CatalogQuery query)
    {
        if (_disposed || Authenticating || _session.Current is not { } session || Reading)
            return;

        using var cancellation = new CancellationTokenSource();
        _readCancellation = cancellation;
        Reading = true;
        ReadMessage = "Đang đọc danh mục sản phẩm…";
        try
        {
            var page = await _products.ListProductsAsync(query, cancellation.Token);
            if (IsCurrentRead(cancellation, session.Generation))
            {
                SetPage(page, query);
                ReadMessage = page.Items.Count == 0
                    ? "Không tìm thấy sản phẩm."
                    : $"Trang {page.PageNumber} · {page.TotalCount} sản phẩm";
            }
        }
        catch (ClientApiException error)
        {
            if (IsCurrentRead(cancellation, session.Generation))
                ReadMessage = DescribeFailure(error.Failure);
        }
        catch (ArgumentException)
        {
            if (IsCurrentRead(cancellation, session.Generation))
                ReadMessage = "Từ khóa tìm kiếm không hợp lệ.";
        }
        catch (OperationCanceledException)
        {
            if (IsCurrentRead(cancellation, session.Generation))
                ReadMessage = "Đã dừng yêu cầu đọc.";
        }
        finally
        {
            if (ReferenceEquals(_readCancellation, cancellation))
            {
                _readCancellation = null;
                Reading = false;
            }
        }
    }

    private bool IsCurrentRead(CancellationTokenSource cancellation, long generation) =>
        ReferenceEquals(_readCancellation, cancellation) && _session.Current?.Generation == generation;

    private void StopRead()
    {
        var request = _readCancellation;
        _readCancellation = null;
        request?.Cancel();
        Reading = false;
    }

    private void ClearRead()
    {
        StopRead();
        SetPage();
        ReadMessage = "";
    }

    private void SetPage(ReadPage<Product>? page = null, CatalogQuery? query = null)
    {
        _page = page;
        _appliedQuery = query;
        OnPropertyChanged(nameof(Products));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
    }

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            UpdateSession();
        else
            Dispatcher.UIThread.Post(UpdateSession);
    }

    private void UpdateSession()
    {
        if (_disposed)
            return;
        var current = _session.Current;
        var previousGeneration = Snapshot?.Generation;
        if (previousGeneration != current?.Generation)
        {
            ClearRead();
            SearchText = "";
            if (!Authenticating)
                ConnectionMessage = current is not null ? "Đã đăng nhập." : DescribeSessionEnd(previousGeneration);
        }
        Snapshot = current;
    }

    private string DescribeSessionEnd(long? previousGeneration) =>
        _session.LastFault is { } fault && fault.Generation == previousGeneration
            ? DescribeFailure(fault.Failure)
            : "Phiên đăng nhập đã kết thúc.";

    private static string DescribeFailure(ApiFailure failure) => failure switch
    {
        ApiFailure.Unauthorized or ApiFailure.NoSession => "Phiên đăng nhập đã hết hiệu lực. Hãy đăng nhập lại.",
        ApiFailure.Forbidden => "Tài khoản không có quyền thực hiện thao tác này.",
        ApiFailure.Network => "Không thể kết nối với máy chủ. Kiểm tra địa chỉ, mạng và chứng chỉ HTTPS.",
        ApiFailure.Timeout => "Máy chủ phản hồi quá thời gian chờ.",
        ApiFailure.InvalidResponse => "Máy chủ trả về dữ liệu không đúng hợp đồng API.",
        _ => "Máy chủ từ chối yêu cầu.",
    };

    private static string DescribeReadAccess(SessionSnapshot session, string feature, string label)
    {
        string status = session.Capabilities.TryGetValue(feature, out var capability)
            ? capability.CanRead ? "Được đọc" : "Không có quyền đọc"
            : "Chưa xác nhận";
        return $"{label} · {status}";
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Changed -= OnSessionChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
        Deactivate();
    }
}
