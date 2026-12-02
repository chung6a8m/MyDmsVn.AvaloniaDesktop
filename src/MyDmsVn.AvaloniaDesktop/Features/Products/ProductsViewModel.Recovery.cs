using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Products;

internal sealed partial class ProductsViewModel
{
    private readonly WriteSettlementHandoff _settlement = new();
    private bool _holdForRecovery;
    private RecoveryCheck? _reviewed;
    private int? _reviewTargetId;
    private int? _recoveredId;

    [ObservableProperty] private string _recoveryMessage = "";
    [ObservableProperty] private Product? _recoveredProduct;

    public bool ShowConfirm => _reviewed?.Certificate is not null;
    public bool HasRecoveredProduct => RecoveredProduct is not null;
    public bool CanRetryRecoveredReadback => _recoveredId.HasValue && RecoveredProduct is null;
    public string RecoveryDecision
    {
        get
        {
            if (_reviewed?.Certificate is not { } certificate)
                return "";
            var label = _reviewed.Kind switch
            {
                "Catalog.products.Create" => "Tạo sản phẩm",
                "Catalog.products.Update" => $"Sửa sản phẩm số {_reviewed.TargetId}",
                "Catalog.products.SetActive" => $"Đổi trạng thái sản phẩm số {_reviewed.TargetId}",
                _ => "Thao tác sản phẩm"
            };
            return $"{label}\nQuyết định {certificate.DecisionId}\nHồ sơ {certificate.CaseId} · {certificate.DecidedAtUtc}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckRecovery))]
    private Task CheckRecoveryAsync() => CanCheckRecovery() ? RunEditorAsync(async (session, request) =>
    {
        RecoveryMessage = "Đang kiểm tra thao tác chờ đối soát…";
        var result = await _catalog.CheckAsync(session, request.Token, _settlement);
        if (!IsCurrent(_editorRequest, request, session))
            return;

        ApplyRecovery(result);
        if (result.Status == RecoveryStatus.ClearedForNewIntent)
            AcknowledgeSettlement(session, result);
        if (result is { Status: RecoveryStatus.Committed, ResultId: > 0 and <= int.MaxValue })
        {
            if (HasEditor && OwnsSubmission(result))
            {
                await ReadBackSubmissionAsync((int)result.ResultId.Value, result, session, request);
                return;
            }
            int id = (int)result.ResultId.Value;
            SetPendingRecoveredReadback(id);
            AcknowledgeSettlement(session, result);
            await ReadRecoveredProductAsync(id, session, request);
        }
    }) : Task.CompletedTask;

    private bool CanCheckRecovery() => CanRead() && !EditorBusy;

    [RelayCommand(CanExecute = nameof(CanConfirmRecovery))]
    private Task ConfirmRecoveryAsync() => CanConfirmRecovery() && _reviewed is { } reviewed
        ? RunEditorAsync(async (session, request) =>
        {
            var result = await _catalog.ConfirmNotExecutedAsync(session, reviewed, request.Token, _settlement);
            if (!IsCurrent(_editorRequest, request, session))
                return;
            ApplyRecovery(result);
            if (result.Status == RecoveryStatus.ClearedForNewIntent)
                AcknowledgeSettlement(session, result);
        })
        : Task.CompletedTask;

    private bool CanConfirmRecovery() => CanRead() && !EditorBusy && ShowConfirm;

    [RelayCommand(CanExecute = nameof(CanOpenRecoveredProduct))]
    private Task OpenRecoveredProductAsync() => CanOpenRecoveredProduct() && RecoveredProduct is { } product
        ? OpenDetailAsync(product.Id)
        : Task.CompletedTask;

    private bool CanOpenRecoveredProduct() => RecoveredProduct is not null && CanOpenEditor();

    [RelayCommand(CanExecute = nameof(CanRetryRecoveryReadback))]
    private Task RetryRecoveryReadbackAsync() => CanRetryRecoveryReadback() && _recoveredId is { } id
        ? RunEditorAsync((session, request) => ReadRecoveredProductAsync(id, session, request))
        : Task.CompletedTask;

    private bool CanRetryRecoveryReadback() => CanRead() && !EditorBusy && CanRetryRecoveredReadback;

    private Task<Product> ReadDetailForSessionAsync(int id, SessionSnapshot session, CancellationToken cancellationToken)
    {
        Task<Product>? detail = null;
        // Capture the read adapter's active session under the same generation guard.
        if (!_session.TryRunIfCurrent(session, () => detail = _reads.GetProductAsync(id, cancellationToken)))
            throw new OperationCanceledException();
        return detail!;
    }

    private async Task ReadRecoveredProductAsync(int id, SessionSnapshot session, CancellationTokenSource request)
    {
        var product = await ReadDetailForSessionAsync(id, session, request.Token);
        if (IsCurrent(_editorRequest, request, session))
        {
            RecoveredProduct = product;
            RecoveryMessage = $"Đã xác nhận thao tác và đọc lại sản phẩm {product.Code} từ máy chủ.";
            NotifyRecoveryState();
        }
    }

    private void ApplyRecovery(RecoveryCheck result)
    {
        _reviewed = result.Status == RecoveryStatus.CertifiedNotExecuted ? result : null;
        // A settled result awaiting reauthorization stays separate from the journal fence.
        // HasUnresolvedSubmission still protects the editor that owns its original intent.
        _holdForRecovery = result.Status is RecoveryStatus.PendingUnknown or RecoveryStatus.DifferentActor
            or RecoveryStatus.Incompatible or RecoveryStatus.StorageUnavailable or RecoveryStatus.CertifiedNotExecuted
            or RecoveryStatus.OutsideFeature;
        if (!HasUnresolvedSubmission || OwnsSubmission(result))
        {
            if (result.Status == RecoveryStatus.ClearedForNewIntent)
            {
                ClearSubmissionCorrelation();
                PrepareReviewedBaseline(result);
            }
            else if (_reviewed?.RejectionCode == "Catalog.ConcurrencyConflict")
            {
                PrepareReviewedBaseline(result);
            }
        }

        RecoveryMessage = result.Status == RecoveryStatus.Clear && HasUnresolvedSubmission
            ? "Nhật ký hiện không còn mục đang chờ. Chưa xác nhận được kết quả của yêu cầu vừa gửi trong editor."
            : DescribeRecovery(result);
        NotifyRecoveryState();
    }

    // Exact terminal evidence from the journal also proves reservation if the store's
    // commit became visible before the original caller resumed from TryReserveAsync.
    private bool OwnsSubmission(RecoveryCheck result) =>
        (ReservedOperationId ?? _submissionReservation?.PreparedOperationId) is { } operationId
        && result.OperationId == operationId;

    private void PrepareReviewedBaseline(RecoveryCheck reviewed)
    {
        if (reviewed.TargetId is not (> 0 and <= int.MaxValue) || HasEditor && _original?.Id != reviewed.TargetId)
            return;
        _reviewTargetId = (int)reviewed.TargetId.Value;
        _needsReview = true;
        ConflictProduct = null;
    }

    private void AcknowledgeSettlement(SessionSnapshot session, RecoveryCheck result) =>
        _session.TryRunIfCurrent(session, () => _settlement.Acknowledge(session, result));

    private void SetPendingRecoveredReadback(int id)
    {
        RecoveredProduct = null;
        _recoveredId = id;
        NotifyRecoveryState();
    }

    private void ResetRecovery()
    {
        _reviewed = null;
        _holdForRecovery = false;
        _recoveredId = null;
        RecoveredProduct = null;
        RecoveryMessage = "";
        NotifyRecoveryState();
    }

    private void NotifyRecoveryState()
    {
        OnPropertyChanged(nameof(RecoveryDecision));
        OnPropertyChanged(nameof(CanRetryRecoveredReadback));
        NotifyEditorState();
    }

    private static string DescribeRecovery(RecoveryCheck result) => result.Status switch
    {
        RecoveryStatus.Clear => "Không có thao tác sản phẩm đang chờ tại máy này.",
        RecoveryStatus.OutsideFeature => "Một tính năng khác có thao tác đang chờ. Mở Kết nối để đối soát.",
        RecoveryStatus.DifferentActor => "Thao tác đang chờ thuộc tài khoản khác. Hãy dùng đúng tài khoản để đối soát.",
        RecoveryStatus.Incompatible => "Thông tin đối soát không tương thích. Thao tác vẫn đang chờ.",
        RecoveryStatus.StorageUnavailable => "Không thể truy cập nhật ký tại máy này. Cần kiểm tra nhật ký trước khi ghi tiếp.",
        RecoveryStatus.SettledResultUnavailable => "Chưa đọc lại được kết quả của thao tác đã đối soát.",
        RecoveryStatus.Committed => $"Đã xác nhận thao tác cho sản phẩm số {result.ResultId}.",
        RecoveryStatus.CertifiedNotExecuted => "Máy chủ xác nhận thao tác chưa thực hiện. Kiểm tra quyết định trước khi mở đường cho một yêu cầu mới.",
        RecoveryStatus.ClearedForNewIntent => "Đã đối soát thao tác cũ. Nếu cần ghi, hãy xem dữ liệu hiện tại và chủ động tạo yêu cầu mới.",
        _ => "Chưa xác định kết quả. Kiểm tra thao tác chờ đối soát trước khi ghi tiếp."
    };
}
