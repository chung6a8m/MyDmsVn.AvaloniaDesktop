using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Security;

internal sealed partial class SecurityViewModel(ISessionClient session, ISecurityApi api,
    SecurityAdministrationService security) : ObservableObject, IDisposable
{
    private static readonly SecurityAction[] UserActions =
    [
        new(SecurityActionKind.Create, "Tạo người dùng"),
        new(SecurityActionKind.Update, "Sửa thông tin"),
        new(SecurityActionKind.SetActive, "Đổi trạng thái hoạt động"),
        new(SecurityActionKind.SetPassword, "Đặt mật khẩu"),
        new(SecurityActionKind.SetMembership, "Đổi thành viên vai trò"),
        new(SecurityActionKind.SetPermission, "Đổi quyền trực tiếp"),
        new(SecurityActionKind.Import, "Nhập quyền từ JSON"),
    ];

    private static readonly SecurityAction[] RoleActions =
    [
        new(SecurityActionKind.Create, "Tạo vai trò"),
        new(SecurityActionKind.Update, "Đổi tên vai trò"),
        new(SecurityActionKind.SetActive, "Đổi trạng thái hoạt động"),
        new(SecurityActionKind.SetPermission, "Đổi quyền của vai trò"),
        new(SecurityActionKind.Import, "Nhập quyền từ JSON"),
    ];

    private SessionSnapshot? _observed;
    private CancellationTokenSource? _request;
    private SecurityEdit? _reviewedEdit;
    private Guid? _reviewedEpoch;
    private RecoveryCheck? _certificate;
    private bool _active;
    private bool _disposed;

    [ObservableProperty] private bool _userSubject = true;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _usersAvailable;
    [ObservableProperty] private bool _rolesAvailable;
    [ObservableProperty] private IReadOnlyList<SecurityUser> _users = [];
    [ObservableProperty] private IReadOnlyList<SecurityRole> _roles = [];
    [ObservableProperty] private SecurityPermissionCatalog? _permissionCatalog;
    [ObservableProperty] private SecurityUser? _selectedUser;
    [ObservableProperty] private SecurityRole? _selectedRole;
    [ObservableProperty] private SecurityAction? _selectedAction;
    [ObservableProperty] private SecurityRole? _relatedRole;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _displayName;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _password;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string? _permissionKey;
    [ObservableProperty] private SecurityPermission? _selectedPermission;
    [ObservableProperty] private SecurityPermission? _selectedCatalogEntry;
    [ObservableProperty] private int _userDecision;
    [ObservableProperty] private string? _importJson;
    [ObservableProperty] private string? _checkKey;
    [ObservableProperty] private string _checkResult = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _reviewSummary = "";
    [ObservableProperty] private IReadOnlyList<ImportAddition> _importAdditions = [];

    public bool RoleSubject => !UserSubject;
    public IReadOnlyList<SecurityAction> Actions => UserSubject ? UserActions : RoleActions;
    public IReadOnlyList<string> UserDecisions { get; } = ["Kế thừa", "Cho phép", "Từ chối"];
    public bool HasSession => _active && _observed is not null;
    public bool FormEnabled => HasSession && !Busy && _reviewedEdit is null && _certificate is null;
    public bool HasReview => _reviewedEdit is not null;
    public bool HasCertificate => _certificate is not null;
    public string CertificateDetails
    {
        get
        {
            if (_certificate is not { Certificate: { } certificate } reviewed)
                return "";

            string target = reviewed.TargetId is { } targetId ? $"ID {targetId}" : "Tạo mới";
            return $"Thao tác: {reviewed.Kind} · {target}\n"
                + $"Mã thao tác: {reviewed.OperationId:D}\n"
                + $"Mã quyết định: {certificate.DecisionId}\n"
                + $"Mã hồ sơ: {certificate.CaseId}\n"
                + $"Thời điểm UTC: {certificate.DecidedAtUtc}";
        }
    }
    public bool HasImportReview => _reviewedEdit is SecurityReviewedImport;
    public string ConfirmLabel => HasImportReview ? "Áp dụng bản xem trước" : "Xác nhận ghi";
    public string ReviewLabel => IsImport ? "Xem trước từ máy chủ" : "Xem lại thao tác";
    public IReadOnlyList<SecurityPermission> Permissions => PermissionCatalog?.Items ?? [];
    public bool HasPermissionCatalog => PermissionCatalog is not null;
    public string CatalogStatus => PermissionCatalog is { } catalog
        ? $"Danh mục máy chủ · Phiên bản {catalog.ApplicationVersion} · {catalog.Items.Count} quyền"
        : "Chưa có danh mục quyền.";

    public string SubjectStatus => (UserSubject ? UsersAvailable : RolesAvailable)
        ? UserSubject ? $"{Users.Count} người dùng" : $"{Roles.Count} vai trò"
        : "Chưa có danh sách theo quyền hiện tại.";

    public string SelectionDetails => UserSubject
        ? SelectedUser is { } user
            ? $"Phiên bản gán quyền {user.AssignmentRevision}\n"
                + $"Vai trò (ID): {ListValues(user.RoleIds)}\n"
                + $"Quyền trực tiếp: {ListValues(user.DirectDecisions.Select(entry =>
                    entry.PermissionKey + " (" + DecisionText(entry.Decision) + ")"))}"
                + (user.IsProtectedAccount ? "\nTài khoản được máy chủ bảo vệ." : "")
            : ""
        : SelectedRole is { } role
            ? $"Phiên bản gán quyền {role.AssignmentRevision}\n"
                + $"Thành viên (ID): {ListValues(role.MemberUserIds)}\n"
                + $"Quyền đã gán: {ListValues(role.PermissionKeys)}"
            : "";

    public bool HasAction => SelectedAction is not null;
    public bool EditName => SelectedAction?.Kind is SecurityActionKind.Create or SecurityActionKind.Update;
    public string NameLabel => UserSubject ? "Tên đăng nhập" : "Tên vai trò";
    public bool EditUserInfo => UserSubject && EditName;
    public bool EditPassword => UserSubject && SelectedAction?.Kind is SecurityActionKind.Create or SecurityActionKind.SetPassword;
    public bool EditEnabled => SelectedAction?.Kind is SecurityActionKind.Create or SecurityActionKind.SetActive
        or SecurityActionKind.SetMembership || RoleSubject && EditPermission;
    public string EnabledLabel => SelectedAction?.Kind switch
    {
        SecurityActionKind.SetMembership => "Là thành viên của vai trò",
        SecurityActionKind.SetPermission => "Gán quyền cho vai trò",
        _ => "Đang hoạt động",
    };
    public bool EditMembership => SelectedAction?.Kind == SecurityActionKind.SetMembership;
    public bool MembershipRolesUnavailable => EditMembership && !RolesAvailable;
    public bool EditPermission => SelectedAction?.Kind == SecurityActionKind.SetPermission;
    public bool EditUserDecision => UserSubject && EditPermission;
    public bool IsImport => SelectedAction?.Kind == SecurityActionKind.Import;

    public void Activate()
    {
        if (_active || _disposed)
            return;
        _active = true;
        Status = "Đăng nhập để quản trị quyền.";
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
        _observed = null;
        CancelRequest();
        ClearPage();
        Status = "";
        NotifyCommands();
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
        if (!_active || ReferenceEquals(_observed, session.Current))
            return;
        _observed = session.Current;
        CancelRequest();
        ClearPage();
        Status = HasSession ? "Phiên đã thay đổi. Tải lại dữ liệu theo quyền hiện tại." : "Đăng nhập để quản trị quyền.";
        NotifyCommands();
    }

    private void CancelRequest()
    {
        var pending = _request;
        _request = null;
        pending?.Cancel();
        Busy = false;
    }

    private void ClearPage()
    {
        ResetRows();
        CheckKey = null;
        SetCertificate(null);
    }

    private void ResetRows()
    {
        ClearReview();
        CheckResult = "";
        UsersAvailable = RolesAvailable = false;
        Users = [];
        Roles = [];
        PermissionCatalog = null;
        SelectedCatalogEntry = null;
        SelectedUser = null;
        SelectedRole = null;
        SelectedAction = null;
        ResetFields();
        OnPropertyChanged(nameof(SubjectStatus));
    }

    private void ResetFields()
    {
        Name = EditName && SelectedAction?.Kind == SecurityActionKind.Update
            ? UserSubject ? SelectedUser?.Username : SelectedRole?.Name : null;
        DisplayName = EditUserInfo && SelectedAction?.Kind == SecurityActionKind.Update ? SelectedUser?.DisplayName : null;
        Email = EditUserInfo && SelectedAction?.Kind == SecurityActionKind.Update ? SelectedUser?.Email : null;
        Password = null;
        SelectedPermission = null;
        PermissionKey = null;
        ImportJson = null;
        RelatedRole = null;
        UserDecision = 0;
        Enabled = SelectedAction?.Kind == SecurityActionKind.Create
            || SelectedAction?.Kind == SecurityActionKind.SetActive
                && (UserSubject ? SelectedUser?.IsActive : SelectedRole?.IsActive) == true;
    }

    partial void OnUserSubjectChanged(bool value)
    {
        SelectedAction = null;
        OnPropertyChanged(nameof(RoleSubject));
        OnPropertyChanged(nameof(Actions));
        OnPropertyChanged(nameof(SubjectStatus));
        OnPropertyChanged(nameof(SelectionDetails));
        NotifyAction();
    }

    partial void OnSelectedUserChanged(SecurityUser? value) => SelectionChanged();
    partial void OnSelectedRoleChanged(SecurityRole? value) => SelectionChanged();
    partial void OnSelectedActionChanged(SecurityAction? value)
    {
        ClearReview();
        ResetFields();
        NotifyAction();
    }

    private void SelectionChanged()
    {
        ClearReview();
        ResetFields();
        OnPropertyChanged(nameof(SelectionDetails));
        NotifyCommands();
    }

    partial void OnRelatedRoleChanged(SecurityRole? value)
    {
        if (EditMembership)
            Enabled = value is not null && SelectedUser?.RoleIds.Contains(value.RoleId) == true;
    }

    partial void OnCheckKeyChanged(string? value) => CheckResult = "";
    partial void OnImportJsonChanged(string? value)
    {
        if (HasImportReview)
        {
            ClearReview();
            Status = "JSON đã thay đổi. Xem trước nội dung mới trước khi áp dụng.";
        }
    }

    partial void OnSelectedCatalogEntryChanged(SecurityPermission? value)
    {
        if (value is not null)
            CheckKey = value.Key;
    }

    partial void OnSelectedPermissionChanged(SecurityPermission? value)
    {
        if (value is not null)
            PermissionKey = value.Key;
    }
    partial void OnBusyChanged(bool value) => NotifyCommands();
    partial void OnUsersAvailableChanged(bool value) => OnPropertyChanged(nameof(SubjectStatus));
    partial void OnRolesAvailableChanged(bool value)
    {
        OnPropertyChanged(nameof(SubjectStatus));
        OnPropertyChanged(nameof(MembershipRolesUnavailable));
    }

    partial void OnPermissionCatalogChanged(SecurityPermissionCatalog? value)
    {
        OnPropertyChanged(nameof(Permissions));
        OnPropertyChanged(nameof(HasPermissionCatalog));
        OnPropertyChanged(nameof(CatalogStatus));
    }

    private void NotifyAction()
    {
        OnPropertyChanged(nameof(HasAction));
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(NameLabel));
        OnPropertyChanged(nameof(EditUserInfo));
        OnPropertyChanged(nameof(EditPassword));
        OnPropertyChanged(nameof(EditEnabled));
        OnPropertyChanged(nameof(EnabledLabel));
        OnPropertyChanged(nameof(EditMembership));
        OnPropertyChanged(nameof(MembershipRolesUnavailable));
        OnPropertyChanged(nameof(EditPermission));
        OnPropertyChanged(nameof(EditUserDecision));
        OnPropertyChanged(nameof(IsImport));
        OnPropertyChanged(nameof(ReviewLabel));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(FormEnabled));
        RefreshCommand.NotifyCanExecuteChanged();
        ReviewCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        CancelReviewCommand.NotifyCanExecuteChanged();
        CheckPermissionCommand.NotifyCanExecuteChanged();
        CheckRecoveryCommand.NotifyCanExecuteChanged();
        ConfirmNotExecutedCommand.NotifyCanExecuteChanged();
    }

    private bool CanContactServer() => HasSession && !Busy;
    private bool CanReview() => FormEnabled && SelectedAction is not null
        && (UserSubject ? UsersAvailable : RolesAvailable);
    private bool CanConfirm() => CanContactServer() && _reviewedEdit is not null && _reviewedEpoch is not null;
    private bool CanCancelReview() => !Busy && HasReview;
    private bool CanConfirmNotExecuted() => CanContactServer() && _certificate is not null;

    [RelayCommand]
    private void ShowUsers() => UserSubject = true;

    [RelayCommand]
    private void ShowRoles() => UserSubject = false;

    [RelayCommand(CanExecute = nameof(CanContactServer))]
    private Task RefreshAsync() => RunAsync(ReloadAsync);

    private async Task ReloadAsync(SessionSnapshot expected, CancellationTokenSource request)
    {
        ResetRows();
        Status = "Đang tải dữ liệu quản trị…";
        await ReadSectionAsync(api.ReadUsersAsync, rows => { Users = rows; UsersAvailable = true; });
        await ReadSectionAsync(api.ReadRolesAsync, rows => { Roles = rows; RolesAvailable = true; });
        await ReadSectionAsync(api.ReadPermissionCatalogAsync, catalog => PermissionCatalog = catalog);
        Publish(expected, request, () => Status = UsersAvailable || RolesAvailable || PermissionCatalog is not null
            ? "" : "Tài khoản hiện tại chưa có quyền xem danh sách hoặc danh mục quyền.");

        async Task ReadSectionAsync<T>(Func<SessionSnapshot, CancellationToken, Task<T>> read, Action<T> show)
        {
            request.Token.ThrowIfCancellationRequested();
            try
            {
                var value = await read(expected, request.Token);
                Publish(expected, request, () => show(value));
            }
            catch (ClientApiException error) when (error.Failure == ApiFailure.Forbidden)
            {
                // The three reads have independent permissions.
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task ReviewAsync() => RunAsync(async (expected, request) =>
    {
        if (SelectedAction is not { } action)
            return;
        var target = UserSubject ? SecurityTarget.User : SecurityTarget.Role;
        var targetId = UserSubject ? SelectedUser?.UserId : SelectedRole?.RoleId;
        var targetRevision = UserSubject ? SelectedUser?.AssignmentRevision : SelectedRole?.AssignmentRevision;
        if (action.Kind != SecurityActionKind.Create && targetId is null)
        {
            Status = UserSubject ? "Chọn người dùng trước khi tiếp tục." : "Chọn vai trò trước khi tiếp tục.";
            return;
        }

        SecurityEdit? edit;
        string summary;
        IReadOnlyList<ImportAddition> additions = [];
        if (action.Kind == SecurityActionKind.Import)
        {
            if (ImportJson is not { } json || string.IsNullOrWhiteSpace(json))
            {
                Status = "Dán JSON cấp quyền trước khi xem trước.";
                return;
            }
            var reviewed = await security.PreviewImportAsync(expected, target, targetId!.Value, json, request.Token);
            if (reviewed.Preview.TargetRevision != targetRevision)
            {
                Publish(expected, request, () =>
                {
                    ResetRows();
                    Status = "Phiên bản đối tượng đã đổi. Tải lại dữ liệu và xem trước lần nữa.";
                });
                return;
            }
            edit = reviewed;
            summary = $"Áp dụng cho {reviewed.Preview.TargetName} (ID {targetId}, phiên bản {targetRevision}). "
                + $"Máy chủ đã đọc {reviewed.Preview.Entries.Count} mục và đề xuất thêm {reviewed.Preview.Additions.Count} quyền.";
            additions = reviewed.Preview.Additions.Select(entry =>
                new ImportAddition(entry.PermissionKey, DecisionText(entry.Granted))).ToArray();
        }
        else
        {
            (edit, summary) = BuildEdit(action, targetId, targetRevision);
            Password = null;
            if (edit is null)
            {
                Status = summary;
                return;
            }
        }

        var (capability, epoch) = await security.AssessReviewAsync(expected, edit.Kind, request.Token);
        Publish(expected, request, () =>
        {
            if (edit is SecurityReviewedImport import && ImportJson != import.Json)
            {
                Status = "JSON đã thay đổi. Xem trước nội dung mới trước khi áp dụng.";
                return;
            }
            _reviewedEdit = capability == WriteCapabilityAssessment.Supported || edit is SecurityReviewedImport ? edit : null;
            _reviewedEpoch = capability == WriteCapabilityAssessment.Supported ? epoch : null;
            ReviewSummary = _reviewedEdit is not null ? summary : "";
            ImportAdditions = additions;
            Status = capability switch
            {
                WriteCapabilityAssessment.Supported => "",
                WriteCapabilityAssessment.MissingPermission => "Tài khoản hiện tại thiếu quyền ghi này.",
                _ => "Máy chủ chưa cung cấp khả năng ghi cho thao tác này.",
            };
            NotifyReview();
        });
    });

    private (SecurityEdit? Edit, string Summary) BuildEdit(SecurityAction action, int? id, long? revision)
    {
        if (EditName && (string.IsNullOrWhiteSpace(Name) || EditUserInfo && string.IsNullOrWhiteSpace(DisplayName)))
            return (null, "Nhập tên và tên hiển thị theo yêu cầu.");
        if (EditPassword && (string.IsNullOrEmpty(Password) || System.Text.Encoding.UTF8.GetByteCount(Password) > 72))
            return (null, "Nhập mật khẩu có độ dài từ 1 đến 72 byte UTF-8.");
        if (EditPermission && string.IsNullOrWhiteSpace(PermissionKey))
            return (null, "Nhập khóa quyền trong danh mục máy chủ.");
        if (EditMembership && RelatedRole is null)
            return (null, "Chọn vai trò để lấy phiên bản gán quyền của vai trò đó.");

        string? email = string.IsNullOrEmpty(Email) ? null : Email;
        string? key = PermissionKey?.Trim();
        bool? decision = UserDecision switch { 1 => true, 2 => false, _ => null };
        SecurityEdit edit = (UserSubject, action.Kind) switch
        {
            (true, SecurityActionKind.Create) => new CreateSecurityUser(Name!, DisplayName!, email, Enabled, Password!),
            (true, SecurityActionKind.Update) => new UpdateSecurityUser(id!.Value, revision!.Value, Name!, DisplayName!, email),
            (true, SecurityActionKind.SetActive) => new SetSecurityUserActive(id!.Value, revision!.Value, Enabled),
            (true, SecurityActionKind.SetPassword) => new SetSecurityUserPassword(id!.Value, revision!.Value, Password!),
            (true, SecurityActionKind.SetMembership) => new SetSecurityUserMembership(id!.Value, revision!.Value,
                RelatedRole!.RoleId, RelatedRole.AssignmentRevision, Enabled),
            (true, SecurityActionKind.SetPermission) => new SetSecurityUserPermission(id!.Value, revision!.Value, key!, decision),
            (false, SecurityActionKind.Create) => new CreateSecurityRole(Name!, Enabled),
            (false, SecurityActionKind.Update) => new UpdateSecurityRole(id!.Value, revision!.Value, Name!),
            (false, SecurityActionKind.SetActive) => new SetSecurityRoleActive(id!.Value, revision!.Value, Enabled),
            (false, SecurityActionKind.SetPermission) => new SetSecurityRolePermission(id!.Value, revision!.Value, key!, Enabled),
            _ => throw new InvalidOperationException("Unexpected Security action."),
        };

        string summary = action.Label;
        if (id.HasValue && action.Kind != SecurityActionKind.Create)
            summary += $" · {(UserSubject ? SelectedUser?.Username : SelectedRole?.Name)} (ID {id}, phiên bản {revision})";
        if (EditName)
            summary += " · " + Name;
        if (EditUserInfo)
            summary += $" · {DisplayName} · Email: {email ?? "trống"}";
        if (EditEnabled)
            summary += $" · {EnabledLabel}: {(Enabled ? "Có" : "Không")}";
        if (EditMembership)
            summary += $" · {RelatedRole!.Name} (ID {RelatedRole.RoleId}, phiên bản {RelatedRole.AssignmentRevision})";
        if (EditPermission)
            summary += " · " + key + (UserSubject ? $" · {DecisionText(decision)}" : "");
        if (EditPassword)
            summary += " · Dùng mật khẩu vừa nhập";
        return (edit, summary);
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => RunAsync(async (expected, request) =>
    {
        if (_reviewedEdit is not { } edit || _reviewedEpoch is not { } epoch)
            return;
        ClearReview();
        ResetFields();
        CheckResult = "";
        Status = "Đang gửi nội dung đã xác nhận…";
        var result = await security.SubmitAsync(expected, edit, request.Token, reviewedEpoch: epoch);
        Publish(expected, request, () =>
        {
            ResetRows();
            ApplyRecovery(result);
        });
    });

    [RelayCommand(CanExecute = nameof(CanCancelReview))]
    private void CancelReview()
    {
        ClearReview();
        Status = "";
    }

    private void ClearReview()
    {
        _reviewedEdit = null;
        _reviewedEpoch = null;
        ReviewSummary = "";
        ImportAdditions = [];
        NotifyReview();
    }

    private void NotifyReview()
    {
        OnPropertyChanged(nameof(HasReview));
        OnPropertyChanged(nameof(HasImportReview));
        OnPropertyChanged(nameof(ConfirmLabel));
        NotifyCommands();
    }

    [RelayCommand(CanExecute = nameof(CanContactServer))]
    private Task CheckPermissionAsync() => RunAsync(async (expected, request) =>
    {
        string? key = CheckKey?.Trim();
        CheckResult = "";
        if (string.IsNullOrWhiteSpace(key))
        {
            CheckResult = "Nhập khóa quyền cần kiểm tra.";
            return;
        }
        bool allowed = await api.CheckPermissionAsync(expected, key, request.Token);
        Publish(expected, request, () =>
        {
            if (CheckKey?.Trim() == key)
                CheckResult = allowed ? "Máy chủ cho phép tài khoản hiện tại." : "Máy chủ từ chối quyền này.";
        });
    });

    [RelayCommand(CanExecute = nameof(CanContactServer))]
    private Task CheckRecoveryAsync() => RunAsync(async (expected, request) =>
    {
        ClearReview();
        ResetFields();
        SetCertificate(null);
        CheckResult = "";
        Status = "Đang đối soát thao tác quản trị…";
        var outcome = await security.CheckAsync(expected, request.Token);
        Publish(expected, request, () =>
        {
            if (outcome.Status is RecoveryStatus.Committed or RecoveryStatus.CertifiedNotExecuted)
                ResetRows();
            ApplyRecovery(outcome);
        });
    });

    [RelayCommand(CanExecute = nameof(CanConfirmNotExecuted))]
    private Task ConfirmNotExecutedAsync() => RunAsync(async (expected, request) =>
    {
        if (_certificate is not { } reviewed)
            return;
        var outcome = await security.ConfirmNotExecutedAsync(expected, reviewed, request.Token);
        Publish(expected, request, () =>
        {
            ResetRows();
            ApplyRecovery(outcome);
        });
    });

    private void ApplyRecovery(RecoveryCheck result)
    {
        SetCertificate(result is
        {
            Status: RecoveryStatus.CertifiedNotExecuted,
            Certificate: not null,
            Kind: not null,
            OperationId: not null
        } ? result : null);
        Status = result.SecurityIssue switch
        {
            SecurityIssue.InvalidEdit => "Nội dung quản trị không hợp lệ. Tải lại dữ liệu để chuẩn bị thao tác.",
            SecurityIssue.PermissionDenied => "Quyền quản trị hiện tại không cho phép thao tác này.",
            SecurityIssue.CapabilityUnavailable => "Khả năng ghi của máy chủ đã thay đổi. Tải lại dữ liệu.",
            SecurityIssue.BaselineUnavailable => "Không kiểm tra được trạng thái hiện tại của đối tượng.",
            SecurityIssue.RevisionConflict => "Đối tượng đã thay đổi trên máy chủ. Tải lại dữ liệu trước khi tạo thao tác mới.",
            SecurityIssue.PreviewStale => "Bản xem trước đã cũ. Tải lại dữ liệu và xem trước lần nữa.",
            _ => result.Status switch
            {
                RecoveryStatus.Committed => result.Security is { } change
                    ? $"Máy chủ đã xác nhận kết quả (ID {result.ResultId}, phiên bản {change.Revision}). "
                        + (change.AddedCount is int count ? $"Đã thêm {count} quyền. " : "")
                        + (change.Changed ? "Tải lại dữ liệu để xem thay đổi." : "Dữ liệu không thay đổi.")
                    : "Máy chủ đã xác nhận kết quả. Tải lại dữ liệu quản trị.",
                RecoveryStatus.CertifiedNotExecuted =>
                    "Máy chủ chứng nhận thao tác chưa thực hiện. Xác nhận giải phóng bản ghi để có thể tạo thao tác mới.",
                RecoveryStatus.ClearedForNewIntent => "Đã giải phóng bản ghi. Tải lại dữ liệu để tạo thao tác mới.",
                RecoveryStatus.Clear => "Không có thao tác quản trị chờ đối soát.",
                RecoveryStatus.OutsideFeature => "Địa chỉ này đang chờ đối soát tại một màn hình khác.",
                RecoveryStatus.DifferentActor => "Đăng nhập bằng tài khoản đã gửi để đối soát thao tác này.",
                RecoveryStatus.StorageUnavailable => "Không mở được kho đối soát. Việc ghi vẫn bị khóa.",
                RecoveryStatus.AdmissionRejected => "Chưa đủ điều kiện ghi. Tải lại dữ liệu theo quyền hiện tại.",
                _ => "Chưa xác định kết quả ghi. Bản ghi được giữ để đối soát.",
            },
        };
        if (result is { Status: RecoveryStatus.PendingUnknown, SecurityIssue: not null })
            Status += " Kết quả ghi chưa được xác định. Bản ghi vẫn chờ đối soát.";
    }

    private void SetCertificate(RecoveryCheck? certificate)
    {
        _certificate = certificate;
        OnPropertyChanged(nameof(HasCertificate));
        OnPropertyChanged(nameof(CertificateDetails));
        NotifyCommands();
    }

    private async Task RunAsync(Func<SessionSnapshot, CancellationTokenSource, Task> run)
    {
        SynchronizeSession();
        if (!_active || _observed is not { } expected || _request is not null)
            return;
        using var request = new CancellationTokenSource();
        _request = request;
        Busy = true;
        try
        {
            await run(expected, request);
        }
        catch (ClientApiException error)
        {
            Publish(expected, request, () => Status = error.Failure switch
            {
                ApiFailure.Forbidden => "Tài khoản hiện tại thiếu quyền thao tác.",
                ApiFailure.Unauthorized or ApiFailure.NoSession => "Phiên đã hết hạn. Đăng nhập để tiếp tục.",
                ApiFailure.Network or ApiFailure.Timeout => "Không kết nối được máy chủ. Kiểm tra kết nối.",
                _ when error.HttpStatus == 409 => "Dữ liệu đã thay đổi. Tải lại dữ liệu để tiếp tục.",
                _ => "Máy chủ không chấp nhận thao tác quản trị.",
            });
        }
        catch (ArgumentException)
        {
            Publish(expected, request, () => Status = "Nội dung quản trị không hợp lệ.");
        }
        catch (OperationCanceledException)
        {
            Publish(expected, request, () => Status = "Thao tác đã bị gián đoạn. Dùng đối soát để kiểm tra kết quả ghi.");
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                Busy = false;
                SynchronizeSession();
            }
        }
    }

    private void Publish(SessionSnapshot expected, CancellationTokenSource request, Action show)
    {
        if (_active && ReferenceEquals(_request, request))
            session.TryRunIfCurrent(expected, show);
    }

    private static string ListValues<T>(IEnumerable<T> values) =>
        string.Join(", ", values) is { Length: > 0 } joined ? joined : "Không có";

    private static string DecisionText(bool? decision) => decision switch { true => "Cho phép", false => "Từ chối", _ => "Kế thừa" };

    public void Dispose()
    {
        Deactivate();
        _disposed = true;
    }

    public enum SecurityActionKind { Create, Update, SetActive, SetPassword, SetMembership, SetPermission, Import }
    public sealed record SecurityAction(SecurityActionKind Kind, string Label);
    public sealed record ImportAddition(string PermissionKey, string Decision);
}
