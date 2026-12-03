using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Security;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    [AvaloniaFact]
    public async Task SecurityShellOpensAnAuthorizedRoleListWhenUserListIsForbidden()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-security-shell-"));
        var rig = new SecurityRig { UsersAllowed = false };
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        using var connection = new ConnectionViewModel(rig, new CatalogReads());
        using var vm = rig.CreateViewModel();
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection,
            new SqliteLocalDraftStore(folder.Paths.DraftDirectory), security: vm);
        window.Show();
        try
        {
            PressShortcut(window, Key.D9, PhysicalKey.Digit9, "9");
            await vm.RefreshCommand.ExecutionTask!;
            Assert.Equal("Quản trị quyền", window.ActivePageTitle);
            var page = window.FindControl<SecurityView>("SecurityHost")!;
            Assert.True(page.IsVisible);
            Assert.Empty(vm.Users);
            Assert.True(vm.RolesAvailable);
            vm.ShowRolesCommand.Execute(null);
            var roles = page.FindControl<DataGrid>("SecurityRoles")!;
            Assert.True(roles.IsVisible);
            Assert.True(roles.IsReadOnly);
            Assert.Same(SecurityRig.Role, Assert.Single(roles.ItemsSource!.Cast<SecurityRole>()));
            Assert.Single(vm.Permissions);

            vm.CheckKey = SecurityRig.Permission.Key;
            await vm.CheckPermissionCommand.ExecuteAsync(null);
            Assert.Contains("cho phép", vm.CheckResult);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.CheckResult);

            PressShortcut(window, Key.D1, PhysicalKey.Digit1, "1");
            Assert.False(page.IsVisible);
            Assert.Empty(vm.Roles);
            Assert.Empty(vm.Permissions);
            Assert.Empty(vm.CheckResult);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task SecurityPasswordReviewClearsTheInputAndRechecksRevokedPermissionBeforeDispatch()
    {
        const string password = "synthetic-headless-password";
        var rig = new SecurityRig();
        using var vm = rig.CreateViewModel();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        vm.SelectedUser = Assert.Single(vm.Users);
        vm.SelectedAction = Action(vm, SecurityViewModel.SecurityActionKind.SetPassword);
        vm.Password = password;

        Assert.False(vm.ConfirmCommand.CanExecute(null));
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(rig.Writes);
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.Null(vm.Password);
        Assert.DoesNotContain(password, vm.ReviewSummary, StringComparison.Ordinal);
        Assert.Empty(rig.Writes);

        rig.UsersAllowed = false;
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(rig.Writes);
        Assert.Null(rig.Pending);
        Assert.False(vm.HasReview);
        Assert.Empty(vm.Users);
        Assert.Contains("Quyền", vm.Status);
    }

    [AvaloniaFact]
    public async Task SecurityImportRequiresFreshPreviewAndSendsTheReviewedTextOnlyOnConfirmation()
    {
        const string firstJson = " { \"schemaVersion\": 1 } ";
        const string reviewedJson = "\n { \"schemaVersion\": 1, \"entries\": [] } \n";
        var rig = new SecurityRig();
        using var vm = rig.CreateViewModel();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        vm.ShowRolesCommand.Execute(null);
        vm.SelectedRole = Assert.Single(vm.Roles);
        vm.SelectedAction = Action(vm, SecurityViewModel.SecurityActionKind.Import);
        vm.ImportJson = firstJson;
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.HasImportReview);
        Assert.Equal(SecurityRig.Permission.Key, Assert.Single(vm.ImportAdditions).PermissionKey);
        Assert.Empty(rig.Writes);
        Assert.Null(rig.Pending);

        vm.ImportJson = reviewedJson;
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(rig.Writes);
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.HasImportReview);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        await vm.ConfirmCommand.ExecuteAsync(null);
        var sent = Assert.IsType<SecurityReviewedImport>(Assert.Single(rig.Writes));
        Assert.Equal(reviewedJson, sent.Json);
        Assert.Equal(SecurityRig.Role.AssignmentRevision, sent.Preview.TargetRevision);
        Assert.Equal(SecurityRig.Role.RoleId, sent.Preview.TargetId);
        Assert.Equal([firstJson, reviewedJson, reviewedJson], rig.PreviewTexts);
        Assert.NotNull(rig.Pending);
        Assert.Equal(1, rig.Dispatches);
        Assert.Null(vm.ImportJson);
        Assert.Contains("đối soát", vm.Status);

        rig.Outcome = new(rig.Pending!, OperationOutcomeState.Committed, SecurityRig.Role.RoleId)
        {
            Security = new(SecurityRig.Role.AssignmentRevision + 1, true, null, 1)
        };
        vm.Deactivate();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.Null(rig.Pending);
        Assert.Single(rig.Writes);
        Assert.Equal(1, rig.Dispatches);
        Assert.Contains("Đã thêm 1 quyền", vm.Status);
    }

    [AvaloniaFact]
    public async Task SecurityDropsAReviewAndDiscardsLateReadsAfterSessionAuthorityChanges()
    {
        var rig = new SecurityRig();
        using var vm = rig.CreateViewModel();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        vm.SelectedUser = Assert.Single(vm.Users);
        vm.SelectedAction = Action(vm, SecurityViewModel.SecurityActionKind.SetPassword);
        vm.Password = "synthetic-password";
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.HasReview);

        rig.ChangeAuthority();
        Assert.False(vm.HasReview);
        Assert.Null(vm.Password);
        Assert.Empty(vm.Users);
        Assert.False(vm.ConfirmCommand.CanExecute(null));

        var late = new TaskCompletionSource<IReadOnlyList<SecurityUser>>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.UsersResponse = late.Task;
        var loading = vm.RefreshCommand.ExecuteAsync(null);
        rig.ChangeAuthority();
        late.SetResult([SecurityRig.User]);
        await loading.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.Empty(vm.Users);
        Assert.Empty(vm.Roles);
        Assert.Empty(rig.Writes);
    }

    [AvaloniaFact]
    public async Task SecurityDoesNotApplyAReviewedActionAfterTheBackendEpochChanges()
    {
        var rig = new SecurityRig();
        using var vm = rig.CreateViewModel();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        vm.ShowRolesCommand.Execute(null);
        vm.SelectedAction = Action(vm, SecurityViewModel.SecurityActionKind.Create);
        vm.Name = "Vai trò tổng hợp";
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmCommand.CanExecute(null));

        rig.Epoch = Guid.NewGuid();
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(rig.Writes);
        Assert.Null(rig.Pending);
        Assert.Contains("Khả năng ghi", vm.Status);
    }

    [AvaloniaFact]
    public async Task SecurityInvalidatesPermissionDecisionAtDispatchAndRecoveryWithoutChangingSession()
    {
        var rig = new SecurityRig();
        var session = rig.Current;
        using var vm = rig.CreateViewModel();
        vm.Activate();
        await vm.RefreshCommand.ExecutionTask!;
        vm.ShowRolesCommand.Execute(null);
        vm.SelectedRole = Assert.Single(vm.Roles);
        vm.SelectedAction = Action(vm, SecurityViewModel.SecurityActionKind.SetPermission);
        vm.PermissionKey = SecurityRig.Permission.Key;
        vm.Enabled = false;
        vm.CheckKey = SecurityRig.Permission.Key;
        await vm.CheckPermissionCommand.ExecuteAsync(null);
        Assert.Contains("cho phép", vm.CheckResult);
        await vm.ReviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmCommand.CanExecute(null));

        var dispatch = new TaskCompletionSource<OperationEvidence?>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.DispatchResponse = dispatch.Task;
        var confirming = vm.ConfirmCommand.ExecuteAsync(null);
        try
        {
            Assert.Equal(1, rig.Dispatches);
            Assert.Empty(vm.CheckResult);
            Assert.Equal(SecurityRig.Permission.Key, vm.CheckKey);
            rig.SalesAllowed = false;
        }
        finally
        {
            dispatch.SetResult(null);
            await confirming;
        }

        var pending = Assert.IsType<PendingOperation>(rig.Pending);
        Assert.Empty(vm.CheckResult);
        await vm.CheckPermissionCommand.ExecuteAsync(null);
        Assert.Contains("từ chối", vm.CheckResult);

        // Server-side policy can change again while the same client lease stays open.
        rig.SalesAllowed = true;
        await vm.CheckPermissionCommand.ExecuteAsync(null);
        Assert.Contains("cho phép", vm.CheckResult);
        rig.SalesAllowed = false;
        rig.Outcome = new(pending, OperationOutcomeState.Committed, SecurityRig.Role.RoleId)
        {
            Security = new(SecurityRig.Role.AssignmentRevision + 1, true, null, null)
        };

        await vm.CheckRecoveryCommand.ExecuteAsync(null);
        Assert.Null(rig.Pending);
        Assert.Empty(vm.CheckResult);
        Assert.Equal(SecurityRig.Permission.Key, vm.CheckKey);
        await vm.CheckPermissionCommand.ExecuteAsync(null);
        Assert.Contains("từ chối", vm.CheckResult);
        Assert.Same(session, rig.Current);
        Assert.Equal(1, rig.Dispatches);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SecurityShowsExactCertificateAndRequiresCurrentDecisionAndActor(bool create)
    {
        var rig = new SecurityRig();
        var pending = new PendingOperation("https://security.test", "master-write-v1", rig.Epoch, 1,
            Guid.NewGuid(), new string('a', 64), create ? "Security.Role.Create" : "Security.Role.Update",
            "POST", "/api/v1/security/mutations", create ? null : SecurityRig.Role.RoleId);
        Assert.True(await rig.TryReserveAsync(pending, TestContext.Current.CancellationToken));
        var certificate = new RecoveryCertificate(Guid.NewGuid().ToString("D"), "security-operator-case",
            "2026-12-03T03:00:00.1234567Z");
        rig.Outcome = new(pending, OperationOutcomeState.CertifiedNotExecuted, Certificate: certificate);
        using var vm = rig.CreateViewModel();
        var page = new SecurityView { DataContext = vm };
        var window = new Window { Content = page };
        window.Show();
        try
        {
            vm.Activate();
            await vm.RefreshCommand.ExecutionTask!;
            var confirm = page.FindControl<Button>("SecurityConfirmCertificate")!;
            var details = page.FindControl<TextBlock>("SecurityCertificateDetails")!;
            Assert.False(confirm.IsEffectivelyVisible);
            Assert.False(vm.ConfirmNotExecutedCommand.CanExecute(null));

            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.True(details.IsEffectivelyVisible);
            Assert.True(confirm.IsEffectivelyVisible);
            Assert.True(confirm.IsEnabled);
            Assert.Contains(pending.Kind, details.Text);
            Assert.Contains(create ? "Tạo mới" : $"ID {pending.TargetId}", details.Text);
            Assert.Contains(pending.OperationId.ToString("D"), details.Text);
            Assert.Contains(certificate.DecisionId, details.Text);
            Assert.Contains(certificate.CaseId, details.Text);
            Assert.Contains(certificate.DecidedAtUtc, details.Text);
            Assert.DoesNotContain(pending.Fingerprint, details.Text);

            rig.Outcome = rig.Outcome with { Certificate = certificate with { DecisionId = Guid.NewGuid().ToString("D") } };
            await vm.ConfirmNotExecutedCommand.ExecuteAsync(null);
            Assert.Equal(pending, rig.Pending);
            Assert.False(confirm.IsEffectivelyVisible);

            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Contains(rig.Outcome.Certificate!.DecisionId, details.Text);
            rig.ChangeActor(2);
            Assert.False(confirm.IsEffectivelyVisible);
            Assert.False(vm.ConfirmNotExecutedCommand.CanExecute(null));
            await vm.ConfirmNotExecutedCommand.ExecuteAsync(null);
            Assert.Equal(pending, rig.Pending);

            rig.ChangeActor(1);
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.True(confirm.IsEnabled);
            await vm.ConfirmNotExecutedCommand.ExecuteAsync(null);
            Assert.Null(rig.Pending);
            Assert.False(confirm.IsEffectivelyVisible);
            Assert.Equal(0, rig.Dispatches);
            Assert.Empty(rig.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    private static SecurityViewModel.SecurityAction Action(SecurityViewModel vm, SecurityViewModel.SecurityActionKind kind) =>
        Assert.Single(vm.Actions, action => action.Kind == kind);

    private sealed class SecurityRig : ISecurityApi, ISessionClient, IPendingOperationStore, IOperationRecoveryApi,
        IOperationMutationApi, IOperationAdmissionPolicy
    {
        public static readonly SecurityUser User = new(2, "operator", "Operator", null, true, 9, [], [], false);
        public static readonly SecurityRole Role = new(3, "Tổ bán hàng", true, 9_007_199_254_740_999, [], []);
        public static readonly SecurityPermission Permission = new("Sales.Read", "Sales", "Đọc bán hàng", "Supported");

        public SecurityViewModel CreateViewModel() => new(this, this, new(this, this, new(this, this, this, this, this)));

        public SessionSnapshot Current { get; private set; } = new(1, ConnectionProfile.Create("Test", "https://security.test"),
            new(1, "operator", "Operator"), new Dictionary<string, SessionCapabilities>());
        public SessionFault? LastFault => null;
        public event Action? Changed;
        public bool UsersAllowed { get; set; } = true;
        public bool SalesAllowed { get; set; } = true;
        public Task<OperationEvidence?>? DispatchResponse { get; set; }
        public Guid Epoch { get; set; } = Guid.NewGuid();
        public Task<IReadOnlyList<SecurityUser>>? UsersResponse { get; set; }
        public List<string> PreviewTexts { get; } = [];
        public List<SecurityEdit> Writes { get; } = [];
        public int Dispatches { get; private set; }
        public PendingOperation? Pending { get; private set; }
        public OperationEvidence? Outcome { get; set; }

        public void ChangeAuthority()
        {
            Current = Current with { Capabilities = new Dictionary<string, SessionCapabilities>() };
            Changed?.Invoke();
        }

        public void ChangeActor(int userId)
        {
            Current = Current with { Generation = Current.Generation + 1, Identity = new(userId, "actor", "Actor") };
            Changed?.Invoke();
        }

        public Task<IReadOnlyList<SecurityUser>> ReadUsersAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            UsersAllowed ? UsersResponse ?? Task.FromResult<IReadOnlyList<SecurityUser>>([User])
                : Task.FromException<IReadOnlyList<SecurityUser>>(new ClientApiException(ApiFailure.Forbidden));

        public Task<IReadOnlyList<SecurityRole>> ReadRolesAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SecurityRole>>([Role]);

        public Task<SecurityPermissionCatalog> ReadPermissionCatalogAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            Task.FromResult(new SecurityPermissionCatalog("1", "catalog-digest", [Permission]));

        public Task<bool> CheckPermissionAsync(SessionSnapshot session, string key, CancellationToken cancellationToken) =>
            Task.FromResult(key == Permission.Key ? SalesAllowed
                : key != SecurityOperations.ManagePermission(SecurityTarget.User) || UsersAllowed);

        public Task<OperationCapabilityContext?> ReadOperationContextAsync(SessionSnapshot session, CancellationToken cancellationToken) =>
            Task.FromResult<OperationCapabilityContext?>(new("master-write-v1", Epoch, session.Identity.UserId,
                SecurityOperations.Kinds.ToHashSet(StringComparer.Ordinal), null));

        public Task<SecurityImportPreview> PreviewImportAsync(SessionSnapshot session, SecurityTarget target, int targetId,
            string json, CancellationToken cancellationToken)
        {
            PreviewTexts.Add(json);
            SecurityImportEntry[] entries = [new(Permission.Key, true)];
            return Task.FromResult(new SecurityImportPreview(1, target, targetId, entries, Role.Name, Role.AssignmentRevision,
                "catalog-digest", entries));
        }

        public WriteIntent PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, SecurityEdit edit)
        {
            Writes.Add(edit);
            return new("https://security.test", "master-write-v1", deploymentEpoch, 1, "", edit.Kind, "POST",
                edit is SecurityReviewedImport ? "/api/v1/security/import/apply" : "/api/v1/security/mutations",
                edit.TargetId, Encoding.UTF8.GetBytes("test-body"),
                edit.ExpectedRevision?.ToString(CultureInfo.InvariantCulture));
        }

        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (!ReferenceEquals(expected, Current))
                return false;
            commit();
            return true;
        }

        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) => Task.FromResult(Pending);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            if (Pending is not null)
                return Task.FromResult(false);
            Pending = pending;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken) => Task.FromResult(Pending == expected && commitIfAuthorized(() => Pending = null));

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken) => Task.FromResult(Outcome);

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> body, string? originalVersion, CancellationToken cancellationToken)
        {
            Assert.Equal(Pending, pending);
            Dispatches++;
            return DispatchResponse ?? Task.FromResult<OperationEvidence?>(null);
        }

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
            CancellationToken cancellationToken) => Task.FromResult(masterFeatureWriteGranted ? session : null);
    }
}
