using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class WriteRecoveryTests
{
    [Theory]
    [InlineData(ApiFailure.Timeout, null)]
    [InlineData(ApiFailure.Unauthorized, 401)]
    [InlineData(ApiFailure.Application, 409)]
    [InlineData(ApiFailure.Application, 500)]
    public async Task OnceDispatchFailsSameOriginStaysFenced(ApiFailure failure, int? status)
    {
        var rig = new Rig { DispatchError = new ClientApiException(failure, httpStatus: status) };
        var attempted = await rig.Send();
        Assert.Equal(RecoveryStatus.PendingUnknown, attempted.Status);
        Assert.Equal(rig.Pending.OperationId, attempted.OperationId);
        Assert.Equal(rig.Pending, rig.Stored);
        var fenced = await rig.Send(rig.NewIntent());
        Assert.Equal(RecoveryStatus.PendingUnknown, fenced.Status);
        Assert.Null(fenced.OperationId);
        Assert.Equal(1, rig.DispatchCount);
    }

    [Fact]
    public async Task CancellationAfterBarrierLeavesPending()
    {
        var rig = new Rig { DispatchError = new OperationCanceledException() };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Send()).Status);
        Assert.Equal(rig.Pending, rig.Stored);
        Assert.Equal(1, rig.DispatchCount);
    }

    [Fact]
    public async Task JournalFailurePreventsTransport()
    {
        var rig = new Rig { JournalError = true };
        Assert.Equal(RecoveryStatus.StorageUnavailable, (await rig.Send()).Status);
        Assert.Equal(0, rig.DispatchCount);
    }

    [Fact]
    public async Task StaleBaselinePreventsReservation()
    {
        var rig = new Rig { CurrentVersion = "CAcGBQQDAgE=" };
        Assert.Equal(RecoveryStatus.AdmissionRejected, (await rig.Send()).Status);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.DispatchCount);
    }

    [Fact]
    public async Task SecondActorCanSeeTheFenceWithoutReadingOutcome()
    {
        var rig = new Rig();
        rig.Stored = rig.Pending;
        rig.Snapshot = rig.Snapshot with { Identity = new(17, "other", "Other") };
        Assert.Equal(RecoveryStatus.DifferentActor, (await rig.Check()).Status);
        Assert.Equal(0, rig.ReadCount);
    }

    [Fact]
    public async Task ExactTerminalCommitSettlesWhileMismatchedEpochDoesNot()
    {
        var rig = new Rig();
        rig.Stored = rig.Pending;
        rig.Evidence = new(rig.Pending with { DeploymentEpoch = Guid.NewGuid() }, OperationOutcomeState.Committed, 32);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Check()).Status);
        Assert.Equal(rig.Pending, rig.Stored);
        rig.Evidence = new(rig.Pending, OperationOutcomeState.Committed, 32);
        var committed = await rig.Check();
        Assert.Equal(RecoveryStatus.Committed, committed.Status);
        Assert.Equal(32, committed.ResultId);
        Assert.Equal(rig.Pending.OperationId, committed.OperationId);
        Assert.Equal(rig.Pending.Kind, committed.Kind);
        Assert.Equal(rig.Pending.TargetId, committed.TargetId);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.DispatchCount);
    }

    [Fact]
    public async Task CertifiedOutcomeRequiresFreshBaselineAndExplicitRecheck()
    {
        var rig = new Rig();
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Send()).Status);
        var certificate = new RecoveryCertificate(Guid.NewGuid().ToString("D"), "case_1", "2026-12-02T01:00:00.0000000Z");
        rig.Evidence = new(rig.Pending, OperationOutcomeState.CertifiedNotExecuted, Certificate: certificate);
        var result = await rig.Check();
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, result.Status);
        Assert.Equal(rig.Pending, rig.Stored);
        rig.CurrentVersion = null;
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Confirm(result)).Status);
        rig.CurrentVersion = Rig.OriginalVersion;
        rig.Evidence = rig.Evidence with { Certificate = certificate with { CaseId = "another" } };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Confirm(result)).Status);
        Assert.Equal(rig.Pending, rig.Stored);
        rig.Evidence = rig.Evidence with { Certificate = certificate };
        Assert.Equal(RecoveryStatus.ClearedForNewIntent, (await rig.Confirm(result)).Status);
        Assert.Null(rig.Stored);
        Assert.Equal(RecoveryStatus.AdmissionRejected, (await rig.Send()).Status);
        Assert.Equal(1, rig.DispatchCount);
    }

    [Fact]
    public async Task SessionGenerationChangeBeforeSendLeavesDurableFence()
    {
        var rig = new Rig { ChangeSessionOnReserve = true };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Send()).Status);
        Assert.Equal(rig.Pending, rig.Stored);
        Assert.Equal(0, rig.DispatchCount);
    }

    [Fact]
    public async Task LegacyIdentityRemainsStoredWithoutReinterpretation()
    {
        var rig = new Rig();
        rig.Stored = rig.Pending with { Protocol = "readback" };
        Assert.Equal(RecoveryStatus.Incompatible, (await rig.Check()).Status);
        Assert.Equal("readback", rig.Stored.Protocol);
        Assert.Equal(0, rig.ReadCount);
    }

    [Fact]
    public async Task AdmissionDenialAndMalformedRecoveryRoutesNeverReachTransport()
    {
        var rig = new Rig { Admitted = false };
        Assert.Equal(RecoveryStatus.AdmissionRejected, (await rig.Send()).Status);
        Assert.Null(rig.Stored);
        Assert.Equal(0, rig.DispatchCount);

        rig.Stored = rig.Pending with { RouteScope = "/api/v1/unknown-route" };
        Assert.Equal(RecoveryStatus.Incompatible, (await rig.Check()).Status);
        Assert.Equal(0, rig.ReadCount);
        Assert.NotNull(rig.Stored);
    }

    [Fact]
    public async Task SettlementResultIsFencedWhenAnotherSessionOpens()
    {
        var rig = new Rig { ChangeSessionOnSettle = true };
        rig.Stored = rig.Pending;
        rig.Evidence = new(rig.Pending, OperationOutcomeState.Committed, 32);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Check()).Status);
        Assert.Null(rig.Stored);
    }

    [Theory]
    [InlineData(OperationOutcomeState.Committed)]
    [InlineData(OperationOutcomeState.CertifiedNotExecuted)]
    public async Task SessionSwitchWhileSettlementWaitsKeepsExactFence(OperationOutcomeState state)
    {
        var rig = new Rig();
        rig.Stored = rig.Pending;
        rig.Evidence = state == OperationOutcomeState.Committed
            ? new(rig.Pending, state, 32)
            : new(rig.Pending, state, Certificate: new(Guid.NewGuid().ToString("D"), "case_1", "2026-12-02T01:00:00.0000000Z"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.BeforeSettleAsync = async () =>
        {
            entered.SetResult();
            await resume.Task;
        };

        var settling = state == OperationOutcomeState.Committed
            ? rig.Check()
            : rig.Confirm(await rig.Check());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        rig.Snapshot = rig.Snapshot with { Generation = 2, Identity = new(17, "other", "Other") };
        resume.SetResult();

        Assert.Equal(RecoveryStatus.PendingUnknown, (await settling).Status);
        Assert.Equal(rig.Pending, rig.Stored);
        Assert.False(await rig.TryReserveAsync(rig.Pending with { ActorUserId = 17, OperationId = Guid.NewGuid() }, TestContext.Current.CancellationToken));
    }

    private sealed class Rig : ISessionClient, IPendingOperationStore, IOperationMutationApi,
        IOperationRecoveryApi, IWriteAdmission, IOperationAdmissionPolicy
    {
        public const string OriginalVersion = "AQIDBAUGBwg=";
        public SessionSnapshot Snapshot { get; set; } = new(1, ConnectionProfile.Create("profile", "https://example.test"),
            new(7, "actor", "Actor"), new Dictionary<string, SessionCapabilities>());
        public WriteIntent Intent { get; }
        public PendingOperation Pending => Intent.Identity;
        public PendingOperation? Stored { get; set; }
        public OperationEvidence? Evidence { get; set; }
        public string? CurrentVersion { get; set; } = OriginalVersion;
        public Exception? DispatchError { get; set; }
        public bool JournalError { get; set; }
        public bool Admitted { get; set; } = true;
        public bool ChangeSessionOnSettle { get; set; }
        public Func<Task>? BeforeSettleAsync { get; set; }
        public bool ChangeSessionOnReserve { get; set; }
        public int DispatchCount { get; private set; }
        public int ReadCount { get; private set; }
        private WriteRecoveryCoordinator Coordinator { get; }

        public Rig()
        {
            Intent = NewIntent();
            Coordinator = new(this, this, this, this, this);
        }

        public WriteIntent NewIntent() => new("https://example.test", "web5-resolution-v1",
            Guid.NewGuid(), 7, new string('a', 64), "Receipt.Update", "PUT",
            "/api/v1/goods-receipts/{receiptId}/draft", 32, "{}"u8, OriginalVersion);
        public Task<RecoveryCheck> Send(WriteIntent? intent = null) => Coordinator.SubmitAsync(Snapshot, intent ?? Intent, this, default);
        public Task<RecoveryCheck> Check() => Coordinator.CheckAsync(Snapshot, default);
        public Task<RecoveryCheck> Confirm(RecoveryCheck check) => Coordinator.ConfirmNotExecutedAsync(Snapshot, check, this, default);

        public SessionSnapshot? Current => Snapshot;

        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (Snapshot.Generation != expected.Generation || Snapshot.Profile != expected.Profile ||
                Snapshot.Identity.UserId != expected.Identity.UserId)
                return false;
            commit();
            return true;
        }

        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) => Task.FromResult(Stored);

        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
        {
            if (JournalError) throw new IOException();
            if (Stored is not null) return Task.FromResult(false);
            Stored = pending;
            if (ChangeSessionOnReserve) Snapshot = Snapshot with { Generation = 2 };
            return Task.FromResult(true);
        }

        public async Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken)
        {
            if (BeforeSettleAsync is not null) await BeforeSettleAsync();
            if (Stored != expected) return false;
            if (!commitIfAuthorized(() => Stored = null)) return false;
            if (ChangeSessionOnSettle) Snapshot = Snapshot with { Generation = 2 };
            return true;
        }

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken cancellationToken)
        {
            Assert.Equal(pending, Stored);
            Assert.Equal(OriginalVersion, originalRowVersion);
            DispatchCount++;
            if (DispatchError is not null) throw DispatchError;
            return Task.FromResult(Evidence);
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            ReadCount++;
            return Task.FromResult(Evidence);
        }

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterFeatureWriteGranted,
            CancellationToken cancellationToken) => Task.FromResult(Admitted ? Snapshot : null);

        public Task<WriteAdmission?> ReadAuthorizedBaselineAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken) =>
            Task.FromResult(CurrentVersion is null ? null : new WriteAdmission(CurrentVersion));
    }
}
