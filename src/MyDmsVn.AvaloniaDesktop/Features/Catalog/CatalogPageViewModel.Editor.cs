using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Catalog;

internal sealed partial class CatalogPageViewModel
{
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void NewEntry()
    {
        if (CanCreate())
            Display(null);
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void CloseEditor()
    {
        if (CanClose())
            ResetEditor();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => CanSave()
        ? SubmitAsync(Original is null ? CatalogWriteAction.Create : CatalogWriteAction.Update)
        : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanToggle))]
    private Task ToggleAsync() => CanToggle() ? SubmitAsync(CatalogWriteAction.SetActive) : Task.CompletedTask;

    private bool CanStartWrite() => !_needsReview && !_recoveryHold && _submission?.Unresolved != true;
    private bool CanCreate() => Ready() && !HasEditor && CanStartWrite() && Supported(_availability.Create);
    private bool CanClose() => Ready() && HasEditor;
    private bool CanSave() => CanEdit && (Original is null || HasUnsavedChanges);
    private bool CanToggle() => Ready() && HasEditor && Original?.RowVersion is not null
        && CanStartWrite() && !HasUnsavedChanges && Supported(_availability.SetActive);

    private Task SubmitAsync(CatalogWriteAction action) => RunAsync(async (session, token) =>
    {
        var existing = Original;
        var fields = Fields;
        var initial = Values.From(existing);
        int? userId = null;
        if (ShowUserId && Clean(fields.UserId) is { } rawUserId)
        {
            if (!TryId(rawUserId, out var value))
            {
                Message = "ID tài khoản phải là số nguyên dương hoặc để trống.";
                return;
            }
            userId = value;
        }

        bool active = action == CatalogWriteAction.SetActive ? !existing!.IsActive : existing?.IsActive ?? true;
        var edit = Kind switch
        {
            CatalogKind.Customers => (CatalogEdit)new CustomerEdit(action, (Customer?)existing, fields.Code,
                fields.Name, Optional(fields.Address, initial.Address, (existing as Customer)?.Address),
                Optional(fields.Phone, initial.Phone, (existing as Customer)?.Phone),
                Optional(fields.TaxCode, initial.TaxCode, (existing as Customer)?.TaxCode), active),
            CatalogKind.Warehouses => new WarehouseEdit(action, (Warehouse?)existing, fields.Code, fields.Name,
                Optional(fields.Address, initial.Address, (existing as Warehouse)?.Address), active),
            CatalogKind.Employees => new EmployeeEdit(action, (Employee?)existing, fields.Code, fields.Name,
                Optional(fields.Phone, initial.Phone, (existing as Employee)?.Phone), userId, active),
            _ => throw new InvalidOperationException("Unsupported catalog page.")
        };

        var submission = new Submission();
        _submission = submission;
        Submitted = edit;
        Errors = [];
        Message = "Đang gửi yêu cầu…";

        CatalogWriteResult result;
        try
        {
            result = await _maintenance.SubmitAsync(session, edit, token, submission.Reservation, _settlements);
            submission.OperationId = submission.Reservation.ReservedOperationId ?? result.Recovery.OperationId;
        }
        finally
        {
            submission.Waiting = false;
        }
        if (!IsCurrent(session))
        {
            NotifyState();
            return;
        }

        Errors = result.Errors.Select(error => $"{FieldLabel(error.Field)} · {ErrorText(error.Code)}").ToArray();
        if (result.Errors.Any(error => error.Code is nameof(WriteCapabilityAssessment.MissingPermission)
            or nameof(WriteCapabilityAssessment.UnsupportedKind) or nameof(WriteCapabilityAssessment.UnsupportedProtocol)
            or nameof(WriteCapabilityAssessment.MissingCatalogConcurrency) or nameof(WriteCapabilityAssessment.UnverifiedContext)))
        {
            _availability = Unverified;
            AvailabilityMessage = "Quyền hoặc giao thức ghi đã thay đổi. Hãy kiểm tra lại quyền ghi.";
        }
        if (result.Current is not null || result.Errors.Any(error => error.Code == "Catalog.ConcurrencyConflict"))
        {
            _needsReview = true;
            CurrentServerRow = result.Current;
        }
        if (result.Recovery.Status == RecoveryStatus.AdmissionRejected)
        {
            Message = _needsReview ? "Dữ liệu đã thay đổi. Đối chiếu trước khi bắt đầu lần sửa mới."
                : "Yêu cầu chưa được ghi.";
            return;
        }
        await ApplyRecoveryAsync(result.Recovery, session, token);
    });

    [RelayCommand(CanExecute = nameof(Ready))]
    private Task CheckRecoveryAsync() => RunAsync(async (session, token) =>
    {
        var result = await _maintenance.CheckAsync(session, Kind, token, _settlements);
        if (IsCurrent(session))
            await ApplyRecoveryAsync(result, session, token);
    });

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => CanConfirm() && _decision is { } decision
        ? RunAsync(async (session, token) =>
        {
            var result = await _maintenance.ConfirmNotExecutedAsync(session, Kind, decision, token, _settlements);
            if (IsCurrent(session))
                await ApplyRecoveryAsync(result, session, token);
        })
        : Task.CompletedTask;

    private bool CanConfirm() => Ready() && NeedsDecision;

    private async Task ApplyRecoveryAsync(RecoveryCheck result, SessionSnapshot session, CancellationToken token)
    {
        _decision = result.Status == RecoveryStatus.CertifiedNotExecuted ? result : null;
        _recoveryHold = result.Status is RecoveryStatus.PendingUnknown or RecoveryStatus.CertifiedNotExecuted
            or RecoveryStatus.DifferentActor or RecoveryStatus.Incompatible or RecoveryStatus.StorageUnavailable
            or RecoveryStatus.OutsideFeature;
        bool owns = result.OperationId is { } operationId && _submission?.Matches(operationId) == true;
        if (owns && result.Status == RecoveryStatus.ClearedForNewIntent)
        {
            _submission = null;
            _needsReview = Original is not null;
        }
        int? newlyCommittedId = null;
        if (result.Status is RecoveryStatus.Committed or RecoveryStatus.ClearedForNewIntent)
        {
            if (result is { Status: RecoveryStatus.Committed, ResultId: > 0 and <= int.MaxValue })
            {
                if (owns)
                    ResetEditor();
                var committedId = (int)result.ResultId.Value;
                var scope = Scope(session);
                if (!_readbacks.TryGetValue(scope, out var ids))
                    _readbacks[scope] = ids = [];
                if (!ids.Contains(committedId))
                    ids.Add(committedId);
                newlyCommittedId = committedId;
            }
            _session.TryRunIfCurrent(session, () => _settlements.Acknowledge(session, result));
        }

        Message = result.Status switch
        {
            RecoveryStatus.Clear when _submission?.Unresolved == true =>
                "Nhật ký hiện trống. Kết quả yêu cầu trong editor vẫn chưa được xác nhận.",
            RecoveryStatus.Clear => "Không có thao tác đang chờ.",
            RecoveryStatus.OutsideFeature => "Thao tác đang chờ thuộc danh mục hoặc tính năng khác. Hãy chọn đúng danh mục hoặc mở Kết nối.",
            RecoveryStatus.DifferentActor => "Thao tác đang chờ thuộc tài khoản đã gửi yêu cầu.",
            RecoveryStatus.Incompatible => "Thông tin đối soát không tương thích. Nhật ký vẫn giữ thao tác.",
            RecoveryStatus.StorageUnavailable => "Không thể truy cập nhật ký. Chưa thể ghi tiếp.",
            RecoveryStatus.SettledResultUnavailable => "Chưa thể đọc lại kết quả đã đối soát.",
            RecoveryStatus.Committed => $"Đã xác nhận ghi cho ID {result.ResultId}.",
            RecoveryStatus.CertifiedNotExecuted => "Máy chủ xác nhận thao tác chưa thực hiện. Hãy xem quyết định.",
            RecoveryStatus.ClearedForNewIntent => "Đã đối soát thao tác cũ. Hãy kiểm tra dữ liệu trước khi tạo yêu cầu mới.",
            _ => "Chưa xác định được kết quả. Hãy kiểm tra thao tác chờ đối soát."
        };
        if (newlyCommittedId is { } id)
        {
            await ReadBackAsync(id, session, token);
            if (IsCurrent(session))
                await ListAsync(_query ?? new CatalogQuery(Clean(Search), IncludeInactive: IncludeInactive));
        }
    }

    [RelayCommand(CanExecute = nameof(CanReadBack))]
    private Task RetryReadBackAsync() => CanReadBack() && ReadbackId is { } id
        ? RunAsync(async (session, token) =>
        {
            try
            {
                await ReadBackAsync(id, session, token);
            }
            catch (ClientApiException error) when (IsCurrent(session))
            {
                var ids = _readbacks[Scope(session)];
                ids.Remove(id);
                ids.Add(id);
                Message = $"Chưa đọc được ID {id}. {DescribeFailure(error)}";
            }
        })
        : Task.CompletedTask;

    private bool CanReadBack() => Ready() && NeedsReadback;

    private async Task ReadBackAsync(int id, SessionSnapshot session, CancellationToken token)
    {
        var row = await ReadDetailAsync(id, session, token);
        if (IsCurrent(session))
        {
            RecoveredRow = row;
            var scope = Scope(session);
            if (_readbacks.TryGetValue(scope, out var ids))
            {
                ids.Remove(id);
                if (ids.Count == 0)
                    _readbacks.Remove(scope);
            }
            Message = $"Đã xác nhận ghi và đọc lại ID {id} từ máy chủ.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenRecovered))]
    private void OpenRecovered()
    {
        if (CanOpenRecovered() && RecoveredRow is { } row)
            Display(row);
    }

    private bool CanOpenRecovered() => Ready() && !HasEditor && HasRecovered;

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private Task CompareAsync() => CanCompare() && Original is { } original
        ? RunAsync(async (session, token) =>
        {
            var current = await ReadDetailAsync(original.Id, session, token);
            if (IsCurrent(session))
                CurrentServerRow = current;
        })
        : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanReedit))]
    private void BeginReedit()
    {
        if (CanReedit() && CurrentServerRow is { } current)
        {
            Display(current);
            Message = "Editor đã mở dữ liệu vừa đối chiếu. Nhập thay đổi để tạo yêu cầu mới.";
        }
    }

    public bool ShowCompare => _needsReview && Original is not null;
    private bool CanCompare() => Ready() && ShowCompare;
    private bool CanReedit() => CanCompare() && CurrentServerRow?.RowVersion is not null
        && !_recoveryHold && _submission?.Unresolved != true;

    private async Task RunAsync(Func<SessionSnapshot, CancellationToken, Task> body)
    {
        if (!Ready() || _current is not { } session)
            return;
        using var request = new CancellationTokenSource();
        _operation = request;
        Busy = true;
        try
        {
            await body(session, request.Token);
        }
        catch (ClientApiException error)
        {
            if (IsCurrent(session))
                Message = DescribeFailure(error);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(session))
                Message = "Yêu cầu đã dừng. Hãy kiểm tra đối soát nếu vừa gửi thao tác ghi.";
        }
        finally
        {
            if (ReferenceEquals(_operation, request))
            {
                _operation = null;
                Busy = false;
            }
        }
    }

    public void DiscardCurrentEditor(SessionSnapshot session)
    {
        if (_current?.Generation == session.Generation)
            ResetEditor();
        else if (_editors.TryGetValue(Scope(session), out var retained) && retained.Generation == session.Generation)
            _editors.Remove(Scope(session));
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
        var current = _session.Current;
        if (_disposed || current?.Generation == _current?.Generation)
            return;

        if (_current is { } previous)
        {
            if (HasUnsavedChanges || _submission?.Unresolved == true)
                _editors[Scope(previous)] = new(previous.Generation, Original, Fields, _submission, Submitted,
                    Errors, _needsReview, HasUnsavedChanges);
        }
        _current = current;
        ClearSession();

        if (current is not null)
        {
            if (_editors.Remove(Scope(current), out var saved))
            {
                Display(saved.Original);
                SetFields(saved.Values);
                Submitted = saved.Edit;
                Errors = saved.Errors;
                _submission = saved.Submission;
                _needsReview = saved.NeedsReview;
                Message = "Đã mở lại editor của tài khoản này. Hãy kiểm tra quyền ghi và thao tác đang chờ.";
            }
        }
        OnPropertyChanged(nameof(Connected));
        SearchCommand.NotifyCanExecuteChanged();
        NotifyPagination();
        NotifyState();
    }

    private void ClearSession()
    {
        Cancel(ref _operation);
        Busy = false;
        Search = null;
        IncludeInactive = false;
        ClearList();
        ResetEditor();
        _availability = Unverified;
        AvailabilityMessage = "";
        Message = "";
        ReferenceId = null;
        ReferenceMessage = "";
        RecoveredRow = null;
        _decision = null;
        _recoveryHold = false;
    }

    private void Display(IManagedCatalogRow? row)
    {
        Original = row;
        SetFields(Values.From(row));
        _needsReview = false;
        CurrentServerRow = null;
        HasEditor = true;
        NotifyState();
    }

    private void ResetEditor()
    {
        HasEditor = false;
        Original = null;
        SetFields(Values.From(null));
        Submitted = null;
        Errors = [];
        _submission = null;
        _needsReview = false;
        CurrentServerRow = null;
        NotifyState();
    }

    private void SetFields(Values values)
    {
        Code = values.Code;
        Name = values.Name;
        Address = values.Address;
        Phone = values.Phone;
        TaxCode = values.TaxCode;
        UserId = values.UserId;
    }

    partial void OnCodeChanged(string? value) => NotifyFields();
    partial void OnNameChanged(string? value) => NotifyFields();
    partial void OnAddressChanged(string? value) => NotifyFields();
    partial void OnPhoneChanged(string? value) => NotifyFields();
    partial void OnTaxCodeChanged(string? value) => NotifyFields();
    partial void OnUserIdChanged(string? value) => NotifyFields();
    partial void OnBusyChanged(bool value) => NotifyState();

    private void NotifyFields()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        SaveCommand.NotifyCanExecuteChanged();
        ToggleCommand.NotifyCanExecuteChanged();
    }

    private void NotifyState()
    {
        NotifyFields();
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(Existing));
        OnPropertyChanged(nameof(ActiveStatus));
        OnPropertyChanged(nameof(ToggleLabel));
        OnPropertyChanged(nameof(HasSubmitted));
        OnPropertyChanged(nameof(SubmittedText));
        OnPropertyChanged(nameof(ShowCompare));
        OnPropertyChanged(nameof(HasComparison));
        OnPropertyChanged(nameof(ComparisonText));
        OnPropertyChanged(nameof(HasRecovered));
        OnPropertyChanged(nameof(RecoveredText));
        OnPropertyChanged(nameof(NeedsReadback));
        OnPropertyChanged(nameof(RetryReadbackLabel));
        OnPropertyChanged(nameof(NeedsDecision));
        OnPropertyChanged(nameof(DecisionText));
        OpenCommand.NotifyCanExecuteChanged();
        NewEntryCommand.NotifyCanExecuteChanged();
        CloseEditorCommand.NotifyCanExecuteChanged();
        RefreshAvailabilityCommand.NotifyCanExecuteChanged();
        ResolveReferenceCommand.NotifyCanExecuteChanged();
        CheckRecoveryCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        RetryReadBackCommand.NotifyCanExecuteChanged();
        OpenRecoveredCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
        BeginReeditCommand.NotifyCanExecuteChanged();
    }

    private static string? Optional(string text, string initial, string? original) =>
        text == initial ? original : string.IsNullOrWhiteSpace(text) ? null : text;

    private static string FieldLabel(string? field) => field switch
    {
        "code" => "Mã",
        "name" => "Tên",
        "address" => "Địa chỉ",
        "phone" => "Điện thoại",
        "taxCode" => "Mã số thuế",
        "userId" => "ID tài khoản",
        _ => "Yêu cầu"
    };

    private static string ErrorText(string code) => code switch
    {
        "Validation.Required" => "cần có giá trị",
        "Validation.MaximumLength" => "vượt quá độ dài cho phép",
        "Catalog.ConcurrencyConflict" => "phiên bản trên máy chủ đã thay đổi",
        nameof(WriteCapabilityAssessment.MissingPermission) => "thiếu quyền ghi",
        _ => code
    };

    private static string DescribeEdit(CatalogEdit edit) => edit.Action == CatalogWriteAction.SetActive
        ? $"{edit.Code} · {(edit.IsActive ? "Đưa vào sử dụng" : "Ngừng sử dụng")}"
        : edit switch
        {
            CustomerEdit customer => DescribeValues(new(edit.Code, edit.Name, customer.Address ?? "", customer.Phone ?? "",
                customer.TaxCode ?? "", "")),
            WarehouseEdit warehouse => DescribeValues(new(edit.Code, edit.Name, warehouse.Address ?? "", "", "", "")),
            EmployeeEdit employee => DescribeValues(new(edit.Code, edit.Name, "", employee.Phone ?? "", "",
                employee.UserId?.ToString(CultureInfo.InvariantCulture) ?? "")),
            _ => throw new InvalidOperationException("Unsupported catalog edit.")
        };

    private static string DescribeRow(IManagedCatalogRow row) =>
        $"{DescribeValues(Values.From(row))}\n{(row.IsActive ? "Đang sử dụng" : "Ngừng sử dụng")} · ID {row.Id}";

    private static string DescribeValues(Values values) => string.Join("\n", new[]
    {
        $"{values.Code} · {values.Name}",
        values.Address.Length == 0 ? "" : $"Địa chỉ: {values.Address}",
        values.Phone.Length == 0 ? "" : $"Điện thoại: {values.Phone}",
        values.TaxCode.Length == 0 ? "" : $"Mã số thuế: {values.TaxCode}",
        values.UserId.Length == 0 ? "" : $"ID tài khoản: {values.UserId}"
    }.Where(value => value.Length > 0));

    private static (ConnectionProfile, int) Scope(SessionSnapshot session) => (session.Profile, session.Identity.UserId);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Changed -= OnSessionChanged;
        _current = null;
        _editors.Clear();
        _readbacks.Clear();
        ClearSession();
    }

    private sealed class Submission
    {
        public WriteReservation Reservation { get; } = new();
        public Guid? OperationId { get; set; }
        public bool Waiting { get; set; } = true;
        public bool Unresolved => Waiting || OperationId.HasValue || Reservation.ReservedOperationId.HasValue;
        public bool Matches(Guid id) => (OperationId ?? Reservation.ReservedOperationId ?? Reservation.PreparedOperationId) == id;
    }

    private sealed record SavedEditor(long Generation, IManagedCatalogRow? Original, Values Values,
        Submission? Submission, CatalogEdit? Edit, IReadOnlyList<string> Errors, bool NeedsReview, bool Dirty);

    private sealed record Values(string Code, string Name, string Address, string Phone, string TaxCode, string UserId)
    {
        public static Values From(IManagedCatalogRow? row) => new(row?.Code ?? "", row?.Name ?? "",
            row switch { Customer customer => customer.Address ?? "", Warehouse warehouse => warehouse.Address ?? "", _ => "" },
            row switch { Customer customer => customer.Phone ?? "", Employee employee => employee.Phone ?? "", _ => "" },
            row is Customer customerRow ? customerRow.TaxCode ?? "" : "",
            row is Employee employeeRow ? employeeRow.UserId?.ToString(CultureInfo.InvariantCulture) ?? "" : "");
    }
}
