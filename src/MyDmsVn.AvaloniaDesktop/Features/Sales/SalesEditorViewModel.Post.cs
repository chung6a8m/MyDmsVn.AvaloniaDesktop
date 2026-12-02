using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed partial class SalesEditorViewModel
{
    private bool _posting;
    public bool HasPendingPost => _baseline.PendingIdentity?.Kind == "Sales.Post";
    public string PostOperation => HasPendingPost ? $"Mã yêu cầu ghi sổ {_baseline.PendingOperationId:D}" : "";

    internal Func<Task<bool>>? ConfirmPostIntent { get; set; }

    private bool CanPost() => CanSubmit() && ServerId.HasValue && !HasChanges;

    [RelayCommand(CanExecute = nameof(CanPost))]
    private Task PostAsync()
    {
        if (!CanPost())
            return Task.CompletedTask;

        if (CommitGridEdit?.Invoke() == false || !CanPost())
        {
            Message = "Hoàn tất ô đang nhập và chọn Lưu nháp máy chủ trước khi ghi sổ.";
            return Task.CompletedTask;
        }
        return RunOnlineAsync(PostCoreAsync);
    }

    private async Task PostCoreAsync(SessionSnapshot session, CancellationToken cancellation)
    {
        var snapshot = Snapshot();
        if (snapshot.SaleId is not { } id || snapshot.OriginalVersion is not { } version)
            return;

        _posting = true;
        NotifyState();
        try
        {
            int revision = _revision;
            SaleDetail server;
            try
            {
                server = await ReadAsync(session, () => _reads.GetSaleAsync(id, cancellation));
            }
            catch (ClientApiException error)
            {
                if (StillOnline(session))
                    ShowPostRejection(error.Code ?? error.Failure.ToString());
                return;
            }

            if (!StillOnline(session) || revision != _revision)
                return;
            if (server.SaleId != id || server.Status != DocumentStatus.Draft || server.Version != version)
            {
                _needsReload = true;
                Message = "Phiếu trên máy chủ đã thay đổi. Hãy mở lại bản máy chủ trước khi ghi sổ.";
                return;
            }
            if (!MatchesServerDraft(snapshot, server))
            {
                Message = "Nội dung đang mở chưa khớp bản máy chủ. Chọn Lưu nháp máy chủ trước khi ghi sổ.";
                return;
            }
            if (ConfirmPostIntent is null || !await ConfirmPostIntent() || !StillOnline(session) || revision != _revision)
                return;

            ValidationMessage = "";
            var draft = new SalesPostDraft(Scope, Key, snapshot, _lastSaved);
            SalesWriteResult result;
            try
            {
                result = await _posts.SubmitAsync(session, id, version, cancellation, settlement: _settlement, draft: draft);
            }
            finally
            {
                AdoptPostDraft(draft.Saved);
            }

            if (!StillOnline(session))
                return;

            await ApplyPostRecoveryAsync(session, result.Recovery, cancellation);
            if (result.Errors.Count != 0 && StillOnline(session))
            {
                ShowErrors(result.Errors);
                if (result.Errors.Any(error => error.Code == "SalesReceipt.InsufficientStock"))
                    Message = "Tồn kho không đủ theo kết quả kiểm tra của máy chủ. Hãy đối soát yêu cầu đang chờ.";
                else if (result.Recovery.Status == RecoveryStatus.AdmissionRejected)
                    ShowPostRejection(result.Errors[0].Code);
                else if (result.Errors.Any(error => error.Code is "Auth.Forbidden" or "Auth.Unauthorized"))
                    Message = "Máy chủ báo quyền ghi sổ hoặc phiên đăng nhập không còn hiệu lực. Hãy đối soát yêu cầu đang chờ.";
                else if (result.Errors.Any(error => error.Code is "SalesReceipt.ConcurrencyConflict" or "SalesReceipt.AlreadyPosted"))
                    Message = "Máy chủ báo phiếu đã thay đổi. Hãy đối soát yêu cầu đang chờ.";
            }
        }
        finally
        {
            _posting = false;
            NotifyState();
        }
    }

    private async Task RecoverPostAsync(SessionSnapshot session, PendingOperation identity,
        CancellationToken cancellation, RecoveryCheck? reviewed = null)
    {
        if (_baseline.OriginalVersion is not { } originalVersion)
            return;
        var draft = new SalesPostDraft(Scope, Key, Snapshot(), _lastSaved);
        RecoveryCheck result;
        try
        {
            result = reviewed is null
                ? await _posts.CheckAsync(session, identity, originalVersion, cancellation, _settlement, draft)
                : await _posts.ConfirmNotExecutedAsync(session, identity, originalVersion, reviewed, cancellation, _settlement, draft);
        }
        finally
        {
            AdoptPostDraft(draft.Saved);
        }
        if (StillOnline(session))
            await ApplyPostRecoveryAsync(session, result, cancellation, allowLegacyTerminal: draft.Saved is null);
    }

    private async Task ApplyPostRecoveryAsync(SessionSnapshot session, RecoveryCheck result, CancellationToken cancellation,
        bool allowLegacyTerminal = false)
    {
        _reviewed = result.Status == RecoveryStatus.CertifiedNotExecuted ? result : null;
        // Only a protected, exact terminal read can repair a draft written by the
        // previous client when its separate journal settlement already completed.
        bool legacyTerminal = allowLegacyTerminal && _baseline.PendingIdentity is { } identity &&
            identity.OperationId == result.OperationId;
        if (result.Status == RecoveryStatus.Committed && result.SalesPost is { } posted && posted.SaleId == ServerId &&
            (_baseline.IsPosted && _baseline.OriginalVersion == posted.Version || legacyTerminal))
        {
            if (legacyTerminal && !await PersistPostStateAsync(Snapshot() with
                {
                    IsPosted = true,
                    OriginalVersion = posted.Version,
                    PendingIdentity = null,
                }))
                return;

            _settlement.Acknowledge(session, result);

            if (!StillOnline(session))
                return;

            SaleDetail detail;
            try
            {
                detail = await ReadAsync(session, () => _reads.GetSaleAsync(posted.SaleId, cancellation));
            }
            catch (ClientApiException)
            {
                if (StillOnline(session))
                    Message = "Máy chủ đã xác nhận ghi sổ. Chọn Mở lại bản máy chủ để tải chi tiết phiếu.";
                return;
            }

            if (!StillOnline(session))
                return;
            if (detail.SaleId != posted.SaleId || detail.Status != DocumentStatus.Posted || detail.Version != posted.Version)
            {
                Message = "Máy chủ đã xác nhận ghi sổ. Chi tiết phiếu chưa khớp với kết quả đã xác nhận.";
                return;
            }
            var accepted = SalesEdit.FromServer(detail, CultureInfo.GetCultureInfo(_baseline.CultureName));
            var clientIds = Snapshot().Lines.Where(line => line.SaleLineId.HasValue)
                .ToDictionary(line => line.SaleLineId!.Value, line => line.LineId);
            accepted = accepted with
            {
                Lines = Array.AsReadOnly(accepted.Lines.Select(line =>
                    line.SaleLineId is { } saleLineId && clientIds.TryGetValue(saleLineId, out var lineId)
                        ? line with { LineId = lineId } : line).ToArray())
            };

            if (await PersistPostStateAsync(accepted))
            {
                LoadFields(accepted);
                _savedRevision = _revision;
                SetServerAmounts(detail);
                Message = $"Đã ghi sổ phiếu {detail.SaleNumber}.";
            }
        }
        else if (result.Status == RecoveryStatus.ClearedForNewIntent && (!HasPendingPost || legacyTerminal))
        {
            if (legacyTerminal && !await PersistPostStateAsync(Snapshot() with { PendingIdentity = null }))
                return;

            _settlement.Acknowledge(session, result);
            Message = "Đã xác nhận yêu cầu ghi sổ cũ chưa thực hiện. Mở lại bản máy chủ trước khi ghi sổ lần mới.";
        }
        else
        {
            Message = result.Status switch
            {
                RecoveryStatus.CertifiedNotExecuted => "Xem quyết định xác nhận yêu cầu ghi sổ chưa thực hiện.",
                RecoveryStatus.AdmissionRejected => "Yêu cầu ghi sổ chưa được chấp nhận.",
                RecoveryStatus.DifferentActor => "Đăng nhập bằng tài khoản đã yêu cầu ghi sổ để đối soát.",
                RecoveryStatus.Incompatible => "Máy chủ hiện tại không hỗ trợ đối soát yêu cầu ghi sổ này.",
                RecoveryStatus.StorageUnavailable => "Không thể đọc hoặc ghi kho nháp và nhật ký ghi sổ.",
                _ when HasPendingPost => "Chưa xác nhận được kết quả ghi sổ. Hãy đối soát yêu cầu đang chờ.",
                _ => "Chưa gửi yêu cầu ghi sổ. Kiểm tra nhật ký thao tác trước khi tiếp tục."
            };
        }
        NotifyState();
    }

    private async Task<bool> PersistPostStateAsync(SalesEdit candidate)
    {
        try
        {
            if (!await _drafts.TrySaveAsync(Scope, Key, _lastSaved, candidate, _lifetime.Token))
            {
                Message = "Nháp đã thay đổi ở cửa sổ khác. Hãy mở lại nháp để đối soát.";
                return false;
            }

            AdoptPostDraft(candidate);
            return true;
        }
        catch (Exception error) when (IsStorageFailure(error) || error is OperationCanceledException or ArgumentException)
        {
            Message = "Không lưu được trạng thái ghi sổ vào kho nháp. Hãy thử đối soát lại.";
            return false;
        }
    }

    private void AdoptPostDraft(SalesEdit? saved)
    {
        if (saved is null)
            return;

        bool becamePosted = !_baseline.IsPosted && saved.IsPosted;
        if (HasPendingPost && saved.PendingIdentity is null && !saved.IsPosted)
            _needsReload = true;

        _lastSaved = _baseline = saved;
        _savedRevision = _revision;
        if (becamePosted)
        {
            ReadOnly = true;
            ServerTotal = ServerCost = ServerGrossProfit = null;
        }
        NotifyState();
    }

    private void ShowPostRejection(string code)
    {
        _needsReload |= code is "SalesReceipt.ConcurrencyConflict" or "SalesReceipt.AlreadyPosted" or "SalesReceipt.DraftRequired";
        Message = code switch
        {
            "Auth.Forbidden" or "Forbidden" or "MissingPermission" => "Tài khoản hiện tại thiếu quyền ghi sổ phiếu bán.",
            "Auth.Unauthorized" or "Unauthorized" or "NoSession" or "Expired" => "Phiên đăng nhập không còn hiệu lực. Hãy đăng nhập để tiếp tục.",
            "SalesReceipt.NotFound" => "Không tìm thấy phiếu bán trên máy chủ.",
            _ when _needsReload => "Phiếu trên máy chủ đã thay đổi. Hãy mở lại bản máy chủ trước khi ghi sổ.",
            _ => $"Yêu cầu ghi sổ chưa được chấp nhận ({code})."
        };
    }

    private void SetServerAmounts(SaleDetail detail)
    {
        ServerTotal = detail.TotalAmount;
        ServerCost = detail.TotalCost;
        ServerGrossProfit = detail.GrossProfit;
    }

    private static bool MatchesServerDraft(SalesEdit snapshot, SaleDetail server)
    {
        if (snapshot.Validate(out var submitted).Count != 0 || submitted is null ||
            submitted.SaleDate != server.SaleDate || submitted.CustomerId != server.Customer.Id ||
            submitted.WarehouseId != server.Warehouse.Id || submitted.EmployeeId != server.Employee.Id ||
            submitted.Note != server.Note || submitted.Lines.Count != server.Lines.Count)
            return false;

        return submitted.Lines.Zip(server.Lines).All(pair =>
            pair.First.SaleLineId == pair.Second.SaleLineId && pair.First.ProductId == pair.Second.ProductId &&
            pair.First.Quantity == pair.Second.Quantity && pair.First.UnitPrice == pair.Second.UnitPrice &&
            pair.First.IsGift == pair.Second.IsGift);
    }
}
