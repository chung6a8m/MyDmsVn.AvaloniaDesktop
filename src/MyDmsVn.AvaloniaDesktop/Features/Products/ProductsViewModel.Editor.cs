using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Products;

internal sealed partial class ProductsViewModel
{
    private Product? _original;
    private ProductWriteAvailability _availability = Unverified;
    private IReadOnlyList<ProductFieldError> _errors = [];
    private bool _needsReview;
    private int? _readbackId;
    private Guid? _submittedOperationId;
    private WriteReservation? _submissionReservation;
    private bool _submissionAwaitingResult;
    private bool _unidentifiedSubmission;

    [ObservableProperty] private bool _hasEditor;
    [ObservableProperty] private bool _editorBusy;
    [ObservableProperty] private string _code = "";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _unit = "";
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _editorMessage = "";
    [ObservableProperty] private ProductEdit? _submitted;
    [ObservableProperty] private Product? _conflictProduct;

    public bool HasUnsavedChanges => HasEditor && _readbackId is null && (_original is { } original
        ? Code != original.Code || Name != original.Name || Unit != original.Unit
        : !string.IsNullOrEmpty(Code) || !string.IsNullOrEmpty(Name) || !string.IsNullOrEmpty(Unit));

    public bool IsCreating => HasEditor && _original is null && _readbackId is null;
    public bool CanEditFields => HasEditor && CanMutate() && !_needsReview && (IsCreating
        ? _availability.Create == WriteCapabilityAssessment.Supported
        : _original?.RowVersion is not null && _availability.Update == WriteCapabilityAssessment.Supported);
    public bool HasConflictProduct => ConflictProduct is not null;
    public bool HasSubmitted => Submitted is not null;
    public bool ShowConflictActions => _needsReview && (_reviewTargetId.HasValue || _original is not null);
    public bool ShowReadback => _readbackId is not null;
    public string EditorHeading => IsCreating ? "Sản phẩm mới" : "Chi tiết sản phẩm";
    public string ActiveAction => IsActive ? "Ngừng sử dụng" : "Đưa vào sử dụng";
    public string ActiveStatus => IsActive ? "Đang sử dụng" : "Ngừng sử dụng";
    public string SubmittedActiveStatus => Submitted?.IsActive == true ? "Đang sử dụng" : "Ngừng sử dụng";
    public string ConflictActiveStatus => ConflictProduct?.IsActive == true ? "Đang sử dụng" : "Ngừng sử dụng";
    public IReadOnlyList<string> ErrorMessages => _errors.Select(DescribeFieldError).ToArray();

    [RelayCommand(CanExecute = nameof(CanOpenProduct))]
    private Task OpenProductAsync() => SelectedProduct is { } product && CanOpenProduct()
        ? OpenDetailAsync(product.Id)
        : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanOpenLookup))]
    private Task OpenLookupAsync() => SelectedLookup is { } product && CanOpenLookup()
        ? OpenDetailAsync(product.Id)
        : Task.CompletedTask;

    private bool CanOpenProduct() => SelectedProduct is not null && CanOpenEditor();
    private bool CanOpenLookup() => SelectedLookup is not null && CanOpenEditor();
    private bool CanOpenEditor() => CanRead() && !HasEditor && !EditorBusy;

    private Task OpenDetailAsync(int id) => RunEditorAsync(async (session, request) =>
    {
        EditorMessage = "Đang đọc chi tiết sản phẩm…";
        var product = await ReadDetailForSessionAsync(id, session, request.Token);
        if (IsCurrent(_editorRequest, request, session))
        {
            ResetEditor();
            Display(product);
            EditorMessage = product.RowVersion is null ? "Máy chủ không cung cấp phiên bản của sản phẩm này." : "";
        }
    });

    [RelayCommand(CanExecute = nameof(CanNewProduct))]
    private void NewProduct()
    {
        if (!CanNewProduct())
            return;
        ResetEditor();
        IsActive = true;
        HasEditor = true;
    }

    private bool CanNewProduct() => CanOpenEditor() && CanMutate()
        && _availability.Create == WriteCapabilityAssessment.Supported;

    [RelayCommand(CanExecute = nameof(CanCloseEditor))]
    private void CloseEditor()
    {
        if (CanCloseEditor())
            ResetEditor();
    }

    private bool CanCloseEditor() => HasEditor && !EditorBusy;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => CanSave()
        ? SubmitAsync(IsCreating ? ProductWriteAction.Create : ProductWriteAction.Update, IsActive)
        : Task.CompletedTask;

    private bool CanSave() => CanEditFields && (IsCreating || HasUnsavedChanges);

    [RelayCommand(CanExecute = nameof(CanChangeActive))]
    private Task ChangeActiveAsync() => CanChangeActive()
        ? SubmitAsync(ProductWriteAction.SetActive, !IsActive)
        : Task.CompletedTask;

    private bool CanChangeActive() => HasEditor && CanMutate() && !_needsReview && !HasUnsavedChanges
        && _original?.RowVersion is not null && _availability.SetActive == WriteCapabilityAssessment.Supported;

    private Guid? ReservedOperationId => _submittedOperationId ?? _submissionReservation?.ReservedOperationId;
    private bool HasUnresolvedSubmission => ReservedOperationId.HasValue || _unidentifiedSubmission;

    private void ClearSubmissionCorrelation()
    {
        _submittedOperationId = null;
        _submissionReservation = null;
        _unidentifiedSubmission = false;
    }

    private bool CanMutate() => CanRead() && !EditorBusy && !_holdForRecovery && _readbackId is null
        && !HasUnresolvedSubmission;

    private Task SubmitAsync(ProductWriteAction action, bool active) => RunEditorAsync(async (session, request) =>
    {
        var edit = new ProductEdit(action, _original, Code ?? "", Name ?? "", Unit ?? "", active);
        Submitted = edit;
        SetErrors([]);
        ConflictProduct = null;
        EditorMessage = "Đang gửi yêu cầu…";

        ProductWriteResult result;
        var reservation = new WriteReservation();
        _submissionReservation = reservation;
        _submissionAwaitingResult = true;
        try
        {
            result = await _catalog.SubmitAsync(session, edit, request.Token, reservation, _settlement);
        }
        finally
        {
            if (ReferenceEquals(_editorRequest, request))
                _submissionAwaitingResult = false;
        }
        if (!IsCurrent(_editorRequest, request, session))
            return;

        SetErrors(result.Errors);
        if (result.Current is not null || result.Errors.Any(error => error.Code == "Catalog.ConcurrencyConflict")
            || result.Recovery.RejectionCode == "Catalog.ConcurrencyConflict")
        {
            _needsReview = true;
            ConflictProduct = result.Current;
            EditorMessage = "Sản phẩm đã thay đổi trên máy chủ. Đối chiếu yêu cầu vừa gửi với dữ liệu hiện tại.";
        }
        else if (result.Recovery.Status == RecoveryStatus.AdmissionRejected)
        {
            EditorMessage = result.Errors.Count > 0 ? "Yêu cầu chưa được ghi." : "Yêu cầu chưa qua kiểm tra trước khi gửi.";
        }

        ApplyAdmissionDenial(result.Errors);
        if (result.Recovery is { Status: RecoveryStatus.Committed, ResultId: > 0 and <= int.MaxValue } committed)
        {
            await ReadBackSubmissionAsync((int)committed.ResultId.Value, committed, session, request);
            return;
        }

        _submittedOperationId = reservation.ReservedOperationId ?? result.Recovery.OperationId;
        _submissionReservation = null;
        if (result.Recovery.Status != RecoveryStatus.AdmissionRejected)
            ApplyRecovery(result.Recovery);
        NotifyEditorState();
    });

    [RelayCommand(CanExecute = nameof(CanLoadConflict))]
    private Task LoadConflictAsync() => CanLoadConflict() && (_original?.Id ?? _reviewTargetId) is { } id
        ? LoadConflictAsync(id)
        : Task.CompletedTask;

    private Task LoadConflictAsync(int id) => RunEditorAsync(async (session, request) =>
    {
        var current = await ReadDetailForSessionAsync(id, session, request.Token);
        if (IsCurrent(_editorRequest, request, session))
        {
            ConflictProduct = current;
            NotifyEditorState();
        }
    });

    private bool CanLoadConflict() => ShowConflictActions && CanRead() && !EditorBusy;

    [RelayCommand(CanExecute = nameof(CanBeginReedit))]
    private void BeginReedit()
    {
        if (!CanBeginReedit() || ConflictProduct is not { } compared)
            return;
        // Start at the compared server values. A new edit never inherits the old payload.
        _needsReview = false;
        ConflictProduct = null;
        SetErrors([]);
        Display(compared);
        EditorMessage = "Đang sửa từ dữ liệu đã đối chiếu. Yêu cầu trước vẫn hiển thị để tham khảo.";
    }

    private bool CanBeginReedit() => CanMutate() && _needsReview && ConflictProduct?.RowVersion is not null;

    [RelayCommand(CanExecute = nameof(CanReadBack))]
    private Task RefreshReadbackAsync() => CanReadBack() && _readbackId is { } id
        ? RunEditorAsync((session, request) => ReadBackAsync(id, session, request))
        : Task.CompletedTask;

    private bool CanReadBack() => CanRead() && !EditorBusy && _readbackId.HasValue;

    private Task ReadBackSubmissionAsync(int id, RecoveryCheck outcome, SessionSnapshot session,
        CancellationTokenSource request)
    {
        ClearSubmissionCorrelation();
        _holdForRecovery = false;
        _reviewed = null;
        _readbackId = id;
        RecoveryMessage = DescribeRecovery(outcome);
        EditorMessage = "Đã xác nhận ghi. Đang đọc lại sản phẩm…";
        NotifyRecoveryState();
        AcknowledgeSettlement(session, outcome);
        return ReadBackAsync(id, session, request);
    }

    private async Task ReadBackAsync(int id, SessionSnapshot session, CancellationTokenSource request)
    {
        var product = await ReadDetailForSessionAsync(id, session, request.Token);
        if (!IsCurrent(_editorRequest, request, session))
            return;

        ResetEditor();
        Display(product);
        EditorMessage = "Đã ghi và đọc lại sản phẩm từ máy chủ.";
        await ListAsync(_appliedQuery ?? new CatalogQuery(QueryText(SearchText), IncludeInactive: IncludeInactive));
    }

    private async Task RunEditorAsync(Func<SessionSnapshot, CancellationTokenSource, Task> run)
    {
        if (!CanRead() || EditorBusy || _session.Current is not { } session || session.Generation != _generation)
            return;

        using var request = new CancellationTokenSource();
        _editorRequest = request;
        EditorBusy = true;
        try
        {
            await run(session, request);
        }
        catch (ClientApiException error)
        {
            if (IsCurrent(_editorRequest, request, session))
                EditorMessage = DescribeFailure(error.Failure);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(_editorRequest, request, session))
                EditorMessage = "Yêu cầu đã dừng. Kiểm tra kết quả đối soát nếu thao tác đã được gửi.";
        }
        finally
        {
            if (ReferenceEquals(_editorRequest, request))
            {
                _editorRequest = null;
                EditorBusy = false;
            }
        }
    }

    private void ApplyAdmissionDenial(IReadOnlyList<ProductFieldError> errors)
    {
        foreach (var error in errors)
        {
            if (error.Code == nameof(WriteCapabilityAssessment.MissingPermission))
            {
                var denied = WriteCapabilityAssessment.MissingPermission;
                SetAvailability(new(denied, denied, denied));
                AvailabilityMessage = "Máy chủ từ chối quyền ghi sản phẩm. Kiểm tra lại quyền trước khi tiếp tục.";
                return;
            }

            if (error.Code is nameof(WriteCapabilityAssessment.MissingCatalogConcurrency)
                or nameof(WriteCapabilityAssessment.UnsupportedKind) or nameof(WriteCapabilityAssessment.UnsupportedProtocol)
                or nameof(WriteCapabilityAssessment.UnverifiedContext))
            {
                SetAvailability(Unverified);
                AvailabilityMessage = DescribeAvailability(Enum.Parse<WriteCapabilityAssessment>(error.Code));
                return;
            }
        }
    }

    private void Display(Product product)
    {
        _original = product;
        Code = product.Code;
        Name = product.Name;
        Unit = product.Unit;
        IsActive = product.IsActive;
        HasEditor = true;
        NotifyEditorState();
    }

    private void SetAvailability(ProductWriteAvailability availability)
    {
        _availability = availability;
        NotifyEditorState();
    }

    private void ResetEditor()
    {
        HasEditor = false;
        _original = null;
        _reviewTargetId = null;
        _needsReview = false;
        _readbackId = null;
        ClearSubmissionCorrelation();
        _submissionAwaitingResult = false;
        Code = "";
        Name = "";
        Unit = "";
        IsActive = false;
        Submitted = null;
        ConflictProduct = null;
        EditorMessage = "";
        SetErrors([]);
        NotifyEditorState();
    }

    partial void OnHasEditorChanged(bool value) => NotifyEditorState();
    partial void OnEditorBusyChanged(bool value) => NotifyEditorState();
    partial void OnCodeChanged(string value) => NotifyFieldState();
    partial void OnNameChanged(string value) => NotifyFieldState();
    partial void OnUnitChanged(string value) => NotifyFieldState();

    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ActiveStatus));
        OnPropertyChanged(nameof(ActiveAction));
    }

    partial void OnSubmittedChanged(ProductEdit? value)
    {
        OnPropertyChanged(nameof(HasSubmitted));
        OnPropertyChanged(nameof(SubmittedActiveStatus));
    }

    partial void OnConflictProductChanged(Product? value)
    {
        OnPropertyChanged(nameof(HasConflictProduct));
        OnPropertyChanged(nameof(ConflictActiveStatus));
        BeginReeditCommand.NotifyCanExecuteChanged();
    }

    private void NotifyFieldState()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        SaveCommand.NotifyCanExecuteChanged();
        ChangeActiveCommand.NotifyCanExecuteChanged();
    }

    private void NotifyEditorState()
    {
        NotifyFieldState();
        OnPropertyChanged(nameof(IsCreating));
        OnPropertyChanged(nameof(EditorHeading));
        OnPropertyChanged(nameof(CanEditFields));
        OnPropertyChanged(nameof(ShowConflictActions));
        OnPropertyChanged(nameof(ShowReadback));
        OnPropertyChanged(nameof(ShowConfirm));
        OnPropertyChanged(nameof(HasRecoveredProduct));
        OpenProductCommand.NotifyCanExecuteChanged();
        OpenLookupCommand.NotifyCanExecuteChanged();
        NewProductCommand.NotifyCanExecuteChanged();
        CloseEditorCommand.NotifyCanExecuteChanged();
        LoadConflictCommand.NotifyCanExecuteChanged();
        BeginReeditCommand.NotifyCanExecuteChanged();
        RefreshReadbackCommand.NotifyCanExecuteChanged();
        RetryRecoveryReadbackCommand.NotifyCanExecuteChanged();
        RefreshAvailabilityCommand.NotifyCanExecuteChanged();
        CheckRecoveryCommand.NotifyCanExecuteChanged();
        ConfirmRecoveryCommand.NotifyCanExecuteChanged();
        OpenRecoveredProductCommand.NotifyCanExecuteChanged();
    }

    private void SetErrors(IReadOnlyList<ProductFieldError> errors)
    {
        _errors = errors;
        OnPropertyChanged(nameof(ErrorMessages));
    }

    private static string DescribeFieldError(ProductFieldError error)
    {
        var field = error.Field switch
        {
            "code" => "Mã",
            "name" => "Tên",
            "unit" => "Đơn vị",
            "isActive" => "Trạng thái",
            _ => "Yêu cầu"
        };
        var reason = error.Code switch
        {
            "Validation.Required" => "cần có giá trị",
            "Validation.MaximumLength" => "vượt quá độ dài cho phép",
            "Validation.InvalidCharacter" => "chứa ký tự không hợp lệ",
            "Catalog.ConcurrencyConflict" => "phiên bản trên máy chủ đã thay đổi",
            "Catalog.InvalidRowVersion" => "thiếu phiên bản sản phẩm hợp lệ",
            "Product.NotFound" => "không tìm thấy sản phẩm",
            nameof(WriteCapabilityAssessment.MissingPermission) => "tài khoản thiếu quyền ghi sản phẩm",
            nameof(WriteCapabilityAssessment.MissingCatalogConcurrency) => "máy chủ thiếu catalog-rowversion-v1",
            nameof(WriteCapabilityAssessment.UnsupportedKind) => "máy chủ chưa công bố loại thao tác",
            nameof(WriteCapabilityAssessment.UnsupportedProtocol) => "máy chủ thiếu master-write-v1",
            nameof(WriteCapabilityAssessment.UnverifiedContext) => "chưa xác nhận được quyền và giao thức",
            _ => "máy chủ từ chối giá trị đã gửi"
        };
        return $"{field} · {reason}.";
    }
}
