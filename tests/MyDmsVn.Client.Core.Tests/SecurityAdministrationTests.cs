using System.Globalization;
using System.Text;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class SecurityAdministrationTests
{
    private const long Revision = 9007199254740993;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnsupportedKindAndRevokedPermissionDoNotReserveAnOperation()
    {
        var rig = new Rig { Supported = [] };
        Assert.Equal(SecurityIssue.CapabilityUnavailable, (await rig.Send()).SecurityIssue);

        rig.Supported = ["Security.User.SetPassword"];
        rig.GrantsBeforeDenial = 1;
        Assert.Equal(SecurityIssue.PermissionDenied, (await rig.Send()).SecurityIssue);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.Dispatches);
    }

    [Fact]
    public async Task BothMembershipRevisionsMustMatchTheReviewedEdit()
    {
        var rig = new Rig { RoleRevision = Revision + 1 };
        var result = await rig.Send(new SetSecurityUserMembership(2, Revision, 3, Revision, true));
        Assert.Equal(SecurityIssue.RevisionConflict, result.SecurityIssue);
        Assert.Equal(0, rig.Dispatches);
        Assert.Null(rig.Stored);
    }

    [Fact]
    public async Task PreviewBindsExactTextSessionEpochAndDigestWithoutReserving()
    {
        var rig = new Rig();
        const string json = " { } ";
        var preview = await rig.Service.PreviewImportAsync(rig.Current, SecurityTarget.User, 2, json, Token);
        Assert.Equal(json, rig.LastPreviewText);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.Dispatches);
        Assert.DoesNotContain(json, preview.ToString(), StringComparison.Ordinal);

        rig.CatalogDigest = "new-digest";
        Assert.Equal(SecurityIssue.PreviewStale, (await rig.Send(preview)).SecurityIssue);
        rig.CatalogDigest = "first-digest";
        rig.Epoch = Guid.NewGuid();
        Assert.Equal(SecurityIssue.PreviewStale, (await rig.Send(preview)).SecurityIssue);
        Assert.Equal(0, rig.Dispatches);
        Assert.Null(rig.Stored);
    }

    [Fact]
    public async Task LostAckUsesSharedFenceAndOnlyExactAuthorizedOutcomeSettles()
    {
        var rig = new Rig();
        var result = await rig.Send();
        var pending = Assert.IsType<PendingOperation>(rig.Stored);
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Status);
        Assert.Equal(pending.OperationId, result.OperationId);
        Assert.DoesNotContain("synthetic-secret", pending.ToString(), StringComparison.Ordinal);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Send()).Status);
        Assert.Equal(1, rig.Dispatches);

        rig.Evidence = new(pending with { Fingerprint = new string('a', 64) }, OperationOutcomeState.Committed, 2)
        {
            Security = new(Revision, true, null, null)
        };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Service.CheckAsync(rig.Current, Token)).Status);

        rig.Evidence = rig.Evidence with { Identity = pending, Security = null };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Service.CheckAsync(rig.Current, Token)).Status);
        Assert.Equal(pending, rig.Stored);

        rig.Evidence = rig.Evidence with { Security = new(Revision, true, null, null) };
        var settled = await rig.Service.CheckAsync(rig.Current, Token);
        Assert.Equal(RecoveryStatus.Committed, settled.Status);
        Assert.Equal(Revision, settled.Security?.Revision);
        Assert.Null(rig.Stored);
        Assert.Equal(1, rig.Dispatches);
    }

    [Fact]
    public async Task BareRevisionConflictKeepsTheDispatchedWriteAndDropsUntrustedErrorText()
    {
        var rig = new Rig
        {
            DispatchError = new(ApiFailure.Application, httpStatus: 409,
                error: new ClientApiError("Security.RevisionConflict", "synthetic-secret", [], null))
        };
        var result = await rig.Send();
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Status);
        Assert.NotNull(rig.Stored);
        Assert.Equal(SecurityIssue.RevisionConflict, result.SecurityIssue);
        Assert.DoesNotContain("synthetic-secret", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, rig.Dispatches);
    }

    [Fact]
    public async Task ReviewedEditCannotCrossADeploymentEpoch()
    {
        var rig = new Rig();
        var edit = new SetSecurityUserPassword(2, Revision, "synthetic-secret");
        var (assessment, epoch) = await rig.Service.AssessReviewAsync(rig.Current, edit.Kind, Token);
        Assert.Equal(WriteCapabilityAssessment.Supported, assessment);

        rig.Epoch = Guid.NewGuid();
        var result = await rig.Service.SubmitAsync(rig.Current, edit, Token, epoch);
        Assert.Equal(SecurityIssue.CapabilityUnavailable, result.SecurityIssue);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.Dispatches);
    }

    [Fact]
    public async Task PasswordLimitUsesUtf8BytesBeforeAdmission()
    {
        var rig = new Rig();
        Assert.Equal(SecurityIssue.InvalidEdit, (await rig.Send(new SetSecurityUserPassword(2, Revision, new string('界', 25)))).SecurityIssue);
        Assert.Equal(0, rig.Dispatches);
        Assert.Null(rig.Stored);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CertifiedDecisionRequiresFreshAuthorizationAndDoesNotRedispatch(bool securityConflict)
    {
        var rig = new Rig();
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Send()).Status);
        var pending = Assert.IsType<PendingOperation>(rig.Stored);
        rig.Evidence = new(pending, OperationOutcomeState.CertifiedNotExecuted,
            Certificate: new(Guid.NewGuid().ToString("D"),
                securityConflict ? $"security-conflict-{pending.OperationId:D}" : "security-review",
                "2026-12-03T03:00:00.0000000Z", securityConflict ? "Security.RevisionConflict" : null));
        var reviewed = await rig.Service.CheckAsync(rig.Current, Token);
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, reviewed.Status);

        rig.GrantsBeforeDenial = 0;
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Service.ConfirmNotExecutedAsync(rig.Current, reviewed, Token)).Status);
        Assert.Equal(pending, rig.Stored);

        rig.GrantsBeforeDenial = 1;
        Assert.Equal(RecoveryStatus.ClearedForNewIntent, (await rig.Service.ConfirmNotExecutedAsync(rig.Current, reviewed, Token)).Status);
        Assert.Null(rig.Stored);
        Assert.Equal(1, rig.Dispatches);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Security.RevisionConflict", false)]
    [InlineData("Security.RevisionConflict", true)]
    public async Task MembershipCertificateRequiresBothBaselines(string? code, bool roleAvailable)
    {
        var rig = new Rig();
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await rig.Send(new SetSecurityUserMembership(2, Revision, 3, Revision, true))).Status);
        var pending = Assert.IsType<PendingOperation>(rig.Stored);
        Assert.Equal(3, pending.RelatedSecurityRoleId);
        rig.Evidence = new(pending, OperationOutcomeState.CertifiedNotExecuted, Certificate:
            new(Guid.NewGuid().ToString("D"), $"security-conflict-{pending.OperationId:D}",
                "2026-12-03T03:00:00.0000000Z", code));
        rig.RoleAvailable = roleAvailable;
        var reviewed = await rig.Service.CheckAsync(rig.Current, Token);
        Assert.Equal(code is null ? RecoveryStatus.PendingUnknown : RecoveryStatus.CertifiedNotExecuted, reviewed.Status);
        var result = await rig.Service.ConfirmNotExecutedAsync(rig.Current, reviewed, Token);
        Assert.Equal(roleAvailable ? RecoveryStatus.ClearedForNewIntent : RecoveryStatus.PendingUnknown, result.Status);
        Assert.Equal(roleAvailable ? null : pending, rig.Stored);
        Assert.Equal(1, rig.Dispatches);
    }

    private sealed class Rig : ISecurityApi, ISessionClient, IPendingOperationStore, IOperationRecoveryApi,
        IOperationMutationApi, IOperationAdmissionPolicy
    {
        public Rig() => Service = new(this, this, new(this, this, this, this, this));

        public SecurityAdministrationService Service { get; }
        public SessionSnapshot Current { get; } = new(1, ConnectionProfile.Create("Test", "https://example.test"),
            new(1, "operator", "Operator"), new Dictionary<string, SessionCapabilities>());
        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public Guid Epoch { get; set; } = Guid.NewGuid();
        public string[] Supported { get; set; } = SecurityOperations.Kinds.ToArray();
        public int GrantsBeforeDenial { get; set; } = int.MaxValue;
        public long RoleRevision { get; set; } = Revision;
        public bool RoleAvailable { get; set; } = true;
        public string CatalogDigest { get; set; } = "first-digest";
        public string? LastPreviewText { get; private set; }
        public PendingOperation? Stored { get; private set; }
        public OperationEvidence? Evidence { get; set; }
        public ClientApiException? DispatchError { get; init; }
        public int Dispatches { get; private set; }

        public Task<RecoveryCheck> Send(SecurityEdit? edit = null) =>
            Service.SubmitAsync(Current, edit ?? new SetSecurityUserPassword(2, Revision, "synthetic-secret"), Token);
        public Task<OperationCapabilityContext?> ReadOperationContextAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult<OperationCapabilityContext?>(new("master-write-v1", Epoch, session.Identity.UserId,
                Supported.ToHashSet(StringComparer.Ordinal), null));
        public Task<bool> CheckPermissionAsync(SessionSnapshot session, string key, CancellationToken ct) =>
            Task.FromResult(GrantsBeforeDenial-- > 0);
        public Task<IReadOnlyList<SecurityUser>> ReadUsersAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SecurityUser>>([new(2, "user", "User", null, true, Revision, [], [], false)]);
        public Task<IReadOnlyList<SecurityRole>> ReadRolesAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SecurityRole>>(RoleAvailable
                ? [new(3, "role", true, RoleRevision, [], [])] : []);
        public Task<SecurityPermissionCatalog> ReadPermissionCatalogAsync(SessionSnapshot session, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<SecurityImportPreview> PreviewImportAsync(SessionSnapshot session, SecurityTarget target, int targetId, string json,
            CancellationToken ct)
        {
            LastPreviewText = json;
            return Task.FromResult(new SecurityImportPreview(1, target, targetId, [], "target", Revision, CatalogDigest, []));
        }
        public WriteIntent PrepareWrite(SessionSnapshot session, Guid deploymentEpoch, SecurityEdit edit) =>
            new("https://example.test", "master-write-v1", deploymentEpoch, 1, "", edit.Kind, "POST",
                edit is SecurityReviewedImport ? "/api/v1/security/import/apply" : "/api/v1/security/mutations",
                edit.TargetId, Encoding.UTF8.GetBytes("test-body"),
                edit.ExpectedRevision?.ToString(CultureInfo.InvariantCulture), (edit as SetSecurityUserMembership)?.RoleId);
        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (expected != Current) return false;
            commit();
            return true;
        }
        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken ct) => Task.FromResult(Stored);
        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken ct)
        {
            if (Stored is not null) return Task.FromResult(false);
            Stored = pending;
            return Task.FromResult(true);
        }
        public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized, CancellationToken ct) =>
            Task.FromResult(Stored == expected && commitIfAuthorized(() => Stored = null));
        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending, CancellationToken ct) =>
            Task.FromResult(Evidence);
        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending, ReadOnlyMemory<byte> body,
            string? originalVersion, CancellationToken ct)
        {
            Assert.Equal(pending, Stored);
            Dispatches++;
            if (DispatchError is { } error) throw error;
            return Task.FromResult<OperationEvidence?>(null);
        }
        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
            CancellationToken ct) => Task.FromResult(masterFeatureWriteGranted ? session : null);
    }
}
