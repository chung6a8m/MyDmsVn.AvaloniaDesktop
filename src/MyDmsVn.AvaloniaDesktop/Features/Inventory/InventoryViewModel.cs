using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Inventory;

internal sealed partial class InventoryViewModel(ISessionClient session, IReadApi reads) : ObservableObject, IDisposable
{
    private static readonly TimeSpan BusinessOffset = TimeSpan.FromHours(7);
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("vi-VN");
    private SessionSnapshot? _observed;
    private CancellationTokenSource? _pending;
    private bool _active;
    private bool _disposed;
    private int _requestedPage = 1;
    private (int Number, int Size, long Total)? _page;

    [ObservableProperty] private string? _warehouseId;
    [ObservableProperty] private string? _productId;
    [ObservableProperty] private string? _search;
    [ObservableProperty] private string? _fromDate;
    [ObservableProperty] private string? _toDate;
    [ObservableProperty] private bool _isStockCard;
    [ObservableProperty] private IReadOnlyList<StockBalance> _balances = [];
    [ObservableProperty] private IReadOnlyList<StockMovement> _movements = [];
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _dataTime = "";

    public bool IsBalances => !IsStockCard;
    public string PageStatus => _page is { } page
        ? $"Trang {page.Number} · Máy chủ báo {page.Total.ToString("N0", DisplayCulture)} dòng" : "";

    public void Activate()
    {
        if (_active || _disposed)
            return;
        _active = true;
        session.Changed += OnSessionChanged;
        SynchronizeSession();
        RefreshCommand.Execute(null);
    }

    public void Deactivate()
    {
        if (!_active)
            return;
        _active = false;
        session.Changed -= OnSessionChanged;
        Clear();
        Status = "";
    }

    [RelayCommand]
    private void ShowBalances() => ChangeMode(false);

    [RelayCommand]
    private void ShowStockCard() => ChangeMode(true);

    private void ChangeMode(bool stockCard)
    {
        if (IsStockCard == stockCard)
            return;
        IsStockCard = stockCard;
        OnPropertyChanged(nameof(IsBalances));
        FilterChanged();
        RefreshCommand.Execute(null);
    }

    partial void OnWarehouseIdChanged(string? value) => FilterChanged();
    partial void OnProductIdChanged(string? value) => FilterChanged();
    partial void OnSearchChanged(string? value) => FilterChanged();
    partial void OnFromDateChanged(string? value) => FilterChanged();
    partial void OnToDateChanged(string? value) => FilterChanged();

    private void FilterChanged()
    {
        Clear();
        Status = "Chọn Tra cứu để áp dụng bộ lọc.";
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RefreshAsync() => LoadAsync(_requestedPage);

    [RelayCommand(CanExecute = nameof(CanNext), AllowConcurrentExecutions = true)]
    private Task NextAsync() => CanNext() ? LoadAsync(_page!.Value.Number + 1) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanPrevious), AllowConcurrentExecutions = true)]
    private Task PreviousAsync() => CanPrevious() ? LoadAsync(_page!.Value.Number - 1) : Task.CompletedTask;

    private bool CanNext() => _page is { } page && page.Number < int.MaxValue
        && (long)page.Number * page.Size < page.Total;
    private bool CanPrevious() => _page?.Number > 1;

    private async Task LoadAsync(int pageNumber)
    {
        if (!_active)
            return;
        SynchronizeSession();
        Clear(pageNumber);
        if (_observed is not { } expected)
        {
            Status = SessionMessage();
            return;
        }

        bool stockCard = IsStockCard;
        if (!TryId(WarehouseId, stockCard, out int warehouse) || !TryId(ProductId, stockCard, out int product))
        {
            Status = stockCard ? "Nhập ID kho và ID sản phẩm là số nguyên dương."
                : "ID kho và ID sản phẩm phải là số nguyên dương nếu có nhập.";
            return;
        }
        string? search = string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();
        DateTimeOffset? from = null;
        DateTimeOffset? to = null;
        if (stockCard)
        {
            if (!TryDayBoundary(FromDate, end: false, out from) || !TryDayBoundary(ToDate, end: true, out to)
                || from > to)
            {
                Status = "Nhập khoảng ngày hợp lệ theo yyyy-MM-dd (UTC+07:00).";
                return;
            }
        }
        else if (search is { Length: > 256 } || search?.Contains('\0') == true)
        {
            Status = "Từ khóa tối đa 256 ký tự và không được chứa ký tự NUL.";
            return;
        }

        using var request = new CancellationTokenSource();
        _pending = request;
        Status = "Đang tải dữ liệu từ máy chủ…";
        try
        {
            if (stockCard)
            {
                var query = new StockCardQuery(warehouse, product, pageNumber, FromUtc: from, ToUtc: to);
                await ReadAsync(expected, request, token => reads.ListStockCardAsync(query, token), rows => Movements = rows);
            }
            else
            {
                var query = new BalanceQuery(pageNumber, WarehouseId: warehouse == 0 ? null : warehouse,
                    ProductId: product == 0 ? null : product, Search: search);
                await ReadAsync(expected, request, token => reads.ListBalancesAsync(query, token), rows => Balances = rows);
            }
        }
        catch (ClientApiException error)
        {
            PublishIfCurrent(expected, request, () => Status = error.Failure switch
            {
                ApiFailure.Forbidden => "Tài khoản hiện tại thiếu quyền đọc dữ liệu này.",
                ApiFailure.Unauthorized or ApiFailure.NoSession => "Phiên đã hết hạn. Đăng nhập để tra cứu.",
                ApiFailure.Network or ApiFailure.Timeout => "Không cập nhật được dữ liệu. Kiểm tra kết nối rồi thử lại.",
                _ => "Không tải được dữ liệu tồn kho từ máy chủ. Vui lòng thử lại.",
            });
        }
        catch (ArgumentException)
        {
            PublishIfCurrent(expected, request, () => Status = "Bộ lọc chứa giá trị không hợp lệ.");
        }
        catch (OperationCanceledException)
        {
            PublishIfCurrent(expected, request, () => Status = "Đã hủy lượt tra cứu.");
        }
        finally
        {
            if (ReferenceEquals(_pending, request))
            {
                _pending = null;
                SynchronizeSession();
            }
        }
    }

    private async Task ReadAsync<T>(SessionSnapshot expected, CancellationTokenSource request,
        Func<CancellationToken, Task<ReadPage<T>>> read, Action<IReadOnlyList<T>> show)
    {
        Task<ReadPage<T>>? pending = null;
        PublishIfCurrent(expected, request, () => pending = read(request.Token));
        if (pending is null)
            return;

        var page = await pending;
        PublishIfCurrent(expected, request, () =>
        {
            show(page.Items);
            _page = (page.PageNumber, page.PageSize, page.TotalCount);
            DataTime = "Nhận lúc " + DateTimeOffset.UtcNow.ToOffset(BusinessOffset)
                .ToString("dd/MM/yyyy HH:mm:ss zzz", DisplayCulture);
            Status = page.Items.Count == 0 ? "Trang này không có dữ liệu." : "";
            NotifyPaging();
        });
    }

    private void PublishIfCurrent(SessionSnapshot expected, CancellationTokenSource request, Action publish)
    {
        if (_active && ReferenceEquals(_pending, request) && session.Current is { } current && SameReadContext(expected, current))
            session.TryRunIfCurrent(current, () =>
            {
                if (SameReadContext(expected, session.Current))
                    publish();
            });
    }

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            SynchronizeSession();
        else
            Dispatcher.UIThread.Post(SynchronizeSession);
    }

    private void SynchronizeSession()
    {
        if (!_active)
            return;
        var current = session.Current;
        if (SameReadContext(_observed, current))
        {
            _observed = current;
            return;
        }
        bool actorChanged = !SameSession(_observed, current);
        _observed = current;
        Clear();
        if (actorChanged)
        {
            WarehouseId = ProductId = Search = FromDate = ToDate = null;
            IsStockCard = current?.Capabilities.GetValueOrDefault("inventory-balances")?.CanRead != true
                && current?.Capabilities.GetValueOrDefault("inventory-stock-card")?.CanRead == true;
            OnPropertyChanged(nameof(IsBalances));
        }
        Status = current is null ? SessionMessage() : "Chọn Tra cứu để tải dữ liệu theo quyền hiện tại.";
    }

    private string SessionMessage() => session.LastFault?.Failure is ApiFailure.Network or ApiFailure.Timeout
        ? "Không cập nhật được dữ liệu. Kiểm tra kết nối rồi đăng nhập lại."
        : "Đăng nhập để tra cứu tồn kho.";

    private static bool SameReadContext(SessionSnapshot? left, SessionSnapshot? right) =>
        SameSession(left, right) && ReadHint(left, "inventory-balances") == ReadHint(right, "inventory-balances")
        && ReadHint(left, "inventory-stock-card") == ReadHint(right, "inventory-stock-card");

    private static bool? ReadHint(SessionSnapshot? current, string feature) =>
        current?.Capabilities.GetValueOrDefault(feature)?.CanRead;

    private static bool SameSession(SessionSnapshot? left, SessionSnapshot? right) =>
        left?.Generation == right?.Generation && left?.Profile == right?.Profile
        && left?.Identity.UserId == right?.Identity.UserId;

    private void Clear(int requestedPage = 1)
    {
        var old = _pending;
        _pending = null;
        old?.Cancel();
        _requestedPage = requestedPage;
        _page = null;
        Balances = [];
        Movements = [];
        DataTime = "";
        NotifyPaging();
    }

    private void NotifyPaging()
    {
        OnPropertyChanged(nameof(PageStatus));
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
    }

    private static bool TryId(string? text, bool required, out int id)
    {
        id = 0;
        return string.IsNullOrWhiteSpace(text) ? !required
            : int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }

    private static bool TryDayBoundary(string? text, bool end, out DateTimeOffset? instant)
    {
        instant = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || (!end && date == DateOnly.MinValue))
            return false;
        instant = new DateTimeOffset(date.ToDateTime(end ? TimeOnly.MaxValue : TimeOnly.MinValue), BusinessOffset).ToUniversalTime();
        return true;
    }

    public void Dispose()
    {
        Deactivate();
        _disposed = true;
    }
}
