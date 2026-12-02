using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Products;

internal sealed partial class ProductsViewModel : ObservableObject, IDisposable
{
    private static readonly ProductWriteAvailability Unverified = new(WriteCapabilityAssessment.UnverifiedContext,
        WriteCapabilityAssessment.UnverifiedContext, WriteCapabilityAssessment.UnverifiedContext);

    private readonly ISessionClient _session;
    private readonly IReadApi _reads;
    private readonly IProductCatalog _catalog;
    private readonly TimeSpan _lookupDelay;
    private long? _generation;
    private long? _activatedGeneration;
    private bool _disposed;
    private CancellationTokenSource? _listRequest;
    private CancellationTokenSource? _lookupRequest;
    private CancellationTokenSource? _availabilityRequest;
    private CancellationTokenSource? _editorRequest;
    private CatalogQuery? _appliedQuery;
    private ReadPage<Product>? _page;

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _includeInactive;
    [ObservableProperty] private string _listMessage = "";
    [ObservableProperty] private bool _listing;
    [ObservableProperty] private Product? _selectedProduct;
    [ObservableProperty] private string _lookupText = "";
    [ObservableProperty] private string _lookupMessage = "";
    [ObservableProperty] private IReadOnlyList<CatalogLookup> _lookupResults = [];
    [ObservableProperty] private CatalogLookup? _selectedLookup;
    [ObservableProperty] private bool _lookingUp;
    [ObservableProperty] private string _availabilityMessage = "Chưa kiểm tra quyền ghi sản phẩm.";

    public ProductsViewModel(ISessionClient session, IReadApi reads, IProductCatalog catalog, TimeSpan? lookupDelay = null)
    {
        _session = session;
        _reads = reads;
        _catalog = catalog;
        _lookupDelay = lookupDelay ?? TimeSpan.FromMilliseconds(300);
        var current = session.Current;
        _generation = current?.Generation;
        _editorScope = EditorScope.For(current);
        session.Changed += OnSessionChanged;
    }

    public bool IsConnected => _generation.HasValue;
    public IReadOnlyList<Product> Products => _page?.Items ?? [];

    public void Activate()
    {
        UpdateSession();
        if (_disposed || _generation is not { } generation || _activatedGeneration == generation)
            return;
        _activatedGeneration = generation;
        _ = SearchAsync();
        _ = RefreshAvailabilityAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true, CanExecute = nameof(CanRead))]
    private Task SearchAsync() => ListAsync(new CatalogQuery(QueryText(SearchText), IncludeInactive: IncludeInactive));

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task PreviousPageAsync() => _appliedQuery is { } query && CanGoBack()
        ? ListAsync(query with { PageNumber = query.PageNumber - 1 })
        : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task NextPageAsync() => _appliedQuery is { } query && CanGoForward()
        ? ListAsync(query with { PageNumber = query.PageNumber + 1 })
        : Task.CompletedTask;

    private bool CanRead() => !_disposed && IsConnected && _session.Current?.Generation == _generation;
    private bool CanGoBack() => CanRead() && !Listing && _page?.PageNumber > 1;
    private bool CanGoForward() => CanRead() && !Listing && _page is { PageNumber: < int.MaxValue } page
        && (long)page.PageNumber * page.PageSize < page.TotalCount;

    [RelayCommand]
    private void CancelList()
    {
        Cancel(ref _listRequest);
        Listing = false;
        ListMessage = "Đã dừng tải danh sách.";
    }

    private async Task ListAsync(CatalogQuery query)
    {
        if (!CanRead() || _session.Current is not { } session || session.Generation != _generation)
            return;

        using var request = new CancellationTokenSource();
        Cancel(ref _listRequest);
        _listRequest = request;
        SetPage(null, null);
        Listing = true;
        ListMessage = "Đang tải danh sách sản phẩm…";
        try
        {
            var page = await _reads.ListProductsAsync(query, request.Token);
            if (IsCurrent(_listRequest, request, session))
            {
                SetPage(page, query);
                ListMessage = page.Items.Count == 0 ? "Không tìm thấy sản phẩm."
                    : $"Trang {page.PageNumber} · {page.TotalCount} sản phẩm";
            }
        }
        catch (ClientApiException error)
        {
            if (IsCurrent(_listRequest, request, session))
                ListMessage = DescribeFailure(error.Failure);
        }
        catch (ArgumentException)
        {
            if (IsCurrent(_listRequest, request, session))
                ListMessage = "Từ khóa tìm kiếm không hợp lệ.";
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(_listRequest, request, session))
                ListMessage = "Đã dừng tải danh sách.";
        }
        finally
        {
            if (ReferenceEquals(_listRequest, request))
            {
                _listRequest = null;
                Listing = false;
            }
        }
    }

    partial void OnSearchTextChanged(string value) => ClearList();
    partial void OnIncludeInactiveChanged(bool value) => ClearList();
    partial void OnListingChanged(bool value) => NotifyPagination();
    partial void OnSelectedProductChanged(Product? value) => OpenProductCommand.NotifyCanExecuteChanged();
    partial void OnSelectedLookupChanged(CatalogLookup? value) => OpenLookupCommand.NotifyCanExecuteChanged();
    partial void OnLookupTextChanged(string value) => _ = LookupAsync(QueryText(value));

    private void ClearList()
    {
        Cancel(ref _listRequest);
        SetPage(null, null);
        Listing = false;
        ListMessage = "";
    }

    private void SetPage(ReadPage<Product>? page, CatalogQuery? query)
    {
        _page = page;
        _appliedQuery = query;
        SelectedProduct = null;
        OnPropertyChanged(nameof(Products));
        NotifyPagination();
    }

    private void NotifyPagination()
    {
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void CancelLookup()
    {
        ClearLookup();
        LookupMessage = "Đã dừng tra mã sản phẩm.";
    }

    private async Task LookupAsync(string? query)
    {
        ClearLookup();
        if (query is null || !CanRead() || _session.Current is not { } session || session.Generation != _generation)
            return;

        using var request = new CancellationTokenSource();
        _lookupRequest = request;
        LookingUp = true;
        try
        {
            await Task.Delay(_lookupDelay, request.Token);
            if (!IsCurrent(_lookupRequest, request, session))
                return;

            var matches = await _reads.LookupAsync(CatalogKind.Products, new LookupQuery(query), request.Token);
            if (IsCurrent(_lookupRequest, request, session))
            {
                LookupResults = matches;
                LookupMessage = matches.Count == 0 ? "Không tìm thấy mã sản phẩm đang sử dụng." : "";
            }
        }
        catch (ClientApiException error)
        {
            if (IsCurrent(_lookupRequest, request, session))
                LookupMessage = DescribeFailure(error.Failure);
        }
        catch (ArgumentException)
        {
            if (IsCurrent(_lookupRequest, request, session))
                LookupMessage = "Từ khóa tra cứu không hợp lệ.";
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(_lookupRequest, request, session))
                LookupMessage = "Đã dừng tra mã sản phẩm.";
        }
        finally
        {
            if (ReferenceEquals(_lookupRequest, request))
            {
                _lookupRequest = null;
                LookingUp = false;
            }
        }
    }

    private void ClearLookup()
    {
        Cancel(ref _lookupRequest);
        SelectedLookup = null;
        LookupResults = [];
        LookupMessage = "";
        LookingUp = false;
    }

    [RelayCommand(CanExecute = nameof(CanRefreshAvailability))]
    private async Task RefreshAvailabilityAsync()
    {
        if (!CanRefreshAvailability() || _session.Current is not { } session || session.Generation != _generation)
            return;

        using var request = new CancellationTokenSource();
        _availabilityRequest = request;
        AvailabilityMessage = "Đang kiểm tra quyền và giao thức ghi…";
        SetAvailability(Unverified);
        RefreshAvailabilityCommand.NotifyCanExecuteChanged();
        try
        {
            var availability = await _catalog.GetWriteAvailabilityAsync(session, request.Token);
            if (IsCurrent(_availabilityRequest, request, session))
            {
                SetAvailability(availability);
                AvailabilityMessage = $"Tạo: {DescribeAvailability(availability.Create)} · "
                    + $"Sửa: {DescribeAvailability(availability.Update)} · "
                    + $"Đổi trạng thái: {DescribeAvailability(availability.SetActive)}";
            }
        }
        catch (ClientApiException error)
        {
            if (IsCurrent(_availabilityRequest, request, session))
                AvailabilityMessage = DescribeFailure(error.Failure);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(_availabilityRequest, request, session))
                AvailabilityMessage = "Chưa xác nhận được quyền ghi. Hãy kiểm tra lại.";
        }
        finally
        {
            if (ReferenceEquals(_availabilityRequest, request))
            {
                _availabilityRequest = null;
                RefreshAvailabilityCommand.NotifyCanExecuteChanged();
            }
        }
    }

    private bool CanRefreshAvailability() => CanRead() && _availabilityRequest is null && !EditorBusy;

    private bool IsCurrent(CancellationTokenSource? current, CancellationTokenSource request, SessionSnapshot session) =>
        !_disposed && ReferenceEquals(current, request) && _generation == session.Generation
        && _session.Current?.Generation == session.Generation;

    private static void Cancel(ref CancellationTokenSource? current)
    {
        var request = current;
        current = null;
        request?.Cancel();
    }

    private static string? QueryText(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string DescribeFailure(ApiFailure failure) => failure switch
    {
        ApiFailure.Unauthorized or ApiFailure.NoSession => "Phiên đã hết hiệu lực. Hãy đăng nhập lại.",
        ApiFailure.Forbidden => "Tài khoản không có quyền thực hiện thao tác này.",
        ApiFailure.Network => "Không thể kết nối với máy chủ qua HTTPS.",
        ApiFailure.Timeout => "Máy chủ phản hồi quá thời gian chờ.",
        ApiFailure.InvalidResponse => "Phản hồi không đúng hợp đồng API.",
        _ => "Máy chủ từ chối yêu cầu."
    };

    private static string DescribeAvailability(WriteCapabilityAssessment assessment) => assessment switch
    {
        WriteCapabilityAssessment.Supported => "được phép",
        WriteCapabilityAssessment.MissingPermission => "thiếu quyền ghi sản phẩm",
        WriteCapabilityAssessment.UnsupportedKind => "máy chủ chưa công bố loại thao tác",
        WriteCapabilityAssessment.MissingCatalogConcurrency => "máy chủ thiếu catalog-rowversion-v1",
        WriteCapabilityAssessment.UnsupportedProtocol => "máy chủ thiếu master-write-v1",
        _ => "chưa xác nhận được quyền và giao thức"
    };

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            UpdateSession();
        else
            Dispatcher.UIThread.Post(UpdateSession);
    }

    private void UpdateSession()
    {
        var current = _session.Current;
        if (_disposed || current?.Generation == _generation)
            return;
        RetainEditor();
        RetainRecoveryReadback();
        _generation = current?.Generation;
        _editorScope = EditorScope.For(current);
        ClearSession();
        RestoreEditor();
        RestoreRecoveryReadback();
        OnPropertyChanged(nameof(IsConnected));
    }

    private void ClearSession()
    {
        SearchText = "";
        IncludeInactive = false;
        ClearList();
        LookupText = "";
        ClearLookup();
        Cancel(ref _editorRequest);
        Cancel(ref _availabilityRequest);
        EditorBusy = false;
        SetAvailability(Unverified);
        ResetEditor();
        ResetRecovery();
        AvailabilityMessage = "Chưa kiểm tra quyền ghi sản phẩm.";
        SearchCommand.NotifyCanExecuteChanged();
        RefreshAvailabilityCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Changed -= OnSessionChanged;
        _generation = null;
        _editorScope = null;
        _retainedEditors.Clear();
        _retainedReadbacks.Clear();
        ClearSession();
    }
}
