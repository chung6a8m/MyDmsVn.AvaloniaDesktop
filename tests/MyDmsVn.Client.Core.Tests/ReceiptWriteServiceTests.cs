using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class ReceiptWriteServiceTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExactLostPostAckSettlesDraftAndNeverDispatchesAgain()
    {
        var rig = new Rig();
        var draft = rig.Draft();

        var attempt = await rig.Service.PostAsync(rig.Session, draft, Cancel);
        Assert.Equal(RecoveryStatus.PendingUnknown, attempt.Recovery.Status);
        var staged = await rig.Drafts.ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.Equal(rig.Pending, staged!.PendingIdentity);
        Assert.NotNull(rig.Pending);
        Assert.Equal(1, rig.Dispatches);

        Assert.Equal(RecoveryStatus.OutsideFeature, (await rig.Coordinator.CheckAsync(rig.Session, Cancel)).Status);
        Assert.Equal(0, rig.Reads);
        Assert.Equal(RecoveryStatus.AdmissionRejected,
            (await rig.Service.PostAsync(rig.Session, rig.Draft(staged), Cancel)).Recovery.Status);

        rig.Evidence = new(rig.Pending!, OperationOutcomeState.Committed, 15)
        {
            ReceiptPost = new(15, DateTimeOffset.UnixEpoch)
        };
        var recovered = rig.Draft(staged);
        var result = await rig.Service.CheckAsync(rig.Session, recovered, Cancel);
        Assert.Equal(RecoveryStatus.Committed, result.Status);
        Assert.Equal(DateTimeOffset.UnixEpoch, result.ReceiptPost!.PostedAtUtc);
        Assert.Null(rig.Pending);
        Assert.Equal(1, rig.Dispatches);
        var settled = await rig.Drafts.ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.True(settled!.IsPosted);
        Assert.Null(settled.PendingIdentity);
        Assert.Equal(rig.Baseline.Version, settled.OriginalVersion);
        Assert.Equal("1970-01-01T00:00:00.0000000Z", settled.PostedAtUtc);
    }

    [Theory]
    [InlineData("no post", "MissingPermission")]
    [InlineData("legacy protocol", "UnsupportedProtocol")]
    [InlineData("stale version", "GoodsReceipt.ConcurrencyConflict")]
    [InlineData("unsaved content", "GoodsReceipt.SaveDraftRequired")]
    public async Task PostCannotReserveBeforeFreshMatchingAuthorizedBaseline(string problem, string code)
    {
        var rig = new Rig();
        var draft = rig.Draft();
        switch (problem)
        {
            case "no post":
                rig.Context = rig.Context with { CanPost = false };
                break;
            case "legacy protocol":
                rig.Context = rig.Context with { Operation = rig.Context.Operation! with { Protocol = "web4-v1" } };
                break;
            case "stale version":
                rig.Baseline = rig.Baseline with { Version = "AAAAAAAAAAI=" };
                break;
            case "unsaved content":
                draft = rig.Draft(draft: rig.Edit with { Note = "saved locally only" });
                break;
        }

        var result = await rig.Service.PostAsync(rig.Session, draft, Cancel);
        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Recovery.Status);
        Assert.Equal(code, Assert.Single(result.Errors).Code);
        Assert.Null(rig.Pending);
        Assert.Equal(0, rig.Dispatches);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OutOfRangeValuationBlocksPostingButAllowsDraftSaves(bool sumOnly)
    {
        var rig = new Rig();
        rig.Baseline = rig.Baseline with
        {
            Lines = sumOnly
                ? [rig.Baseline.Lines[0] with { Quantity = 500000000000m, UnitCost = 1000000000000m },
                    new(10, 2, 8, 500000000000m, 1000000000000m, "Q - Second product", true)]
                : [rig.Baseline.Lines[0] with { Quantity = 1000000000000m, UnitCost = 1000000000000m }]
        };
        var edit = ReceiptEdit.FromServer(rig.Baseline, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Empty(edit.Validate(out var submission));
        Assert.Null(submission!.PreviewTotal);

        var result = await rig.Service.PostAsync(rig.Session, rig.Draft(draft: edit), Cancel);

        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Recovery.Status);
        Assert.Equal("GoodsReceipt.ValuationOutOfRange", Assert.Single(result.Errors).Code);
        Assert.Null(rig.Pending);
        Assert.Equal(0, rig.Reservations);
        Assert.Equal(0, rig.Dispatches);
        Assert.Null(await rig.Drafts.ReadAsync(rig.Scope, "receipt:15", Cancel));

        Assert.True(await rig.Drafts.TrySaveAsync(rig.Scope, "receipt:15", null, edit, Cancel));
        var save = await rig.Service.SubmitAsync(rig.Session, rig.Draft(edit), Cancel);
        Assert.Equal(RecoveryStatus.PendingUnknown, save.Recovery.Status);
        Assert.Equal("Receipt.Update", rig.Pending?.Kind);
        Assert.Equal(1, rig.Reservations);
        Assert.Equal(1, rig.Dispatches);
    }

    [Fact]
    public async Task ValuationAtStorageLimitCanReserveAndDispatchPost()
    {
        var rig = new Rig();
        rig.Baseline = rig.Baseline with
        {
            Lines = [rig.Baseline.Lines[0] with { Quantity = 999999999999m, UnitCost = 1000000000000m },
                new(10, 2, 8, 1m, 999999999999.9999m, "Q - Second product", true)]
        };
        var edit = ReceiptEdit.FromServer(rig.Baseline, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(999999999999999999999999.9999m, edit.PreviewTotal);

        var result = await rig.Service.PostAsync(rig.Session, rig.Draft(draft: edit), Cancel);

        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.Empty(result.Errors);
        Assert.Equal("Receipt.Post", rig.Pending?.Kind);
        Assert.Equal(1, rig.Reservations);
        Assert.Equal(1, rig.Dispatches);
    }


    [Fact]
    public async Task MissingJournalDoesNotCertifyOrSettleAPendingReceipt()
    {
        var rig = new Rig();
        var draft = rig.Draft();
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Service.PostAsync(rig.Session, draft, Cancel)).Recovery.Status);
        rig.Evidence = new(rig.Pending!, OperationOutcomeState.Committed, 15)
        {
            ReceiptPost = new(15, DateTimeOffset.UnixEpoch)
        };
        rig.Pending = null;

        var result = await rig.Service.CheckAsync(rig.Session, rig.Draft(draft.Saved), Cancel);
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Status);
        Assert.Equal(0, rig.Reads);
    }

    [Fact]
    public async Task CreateCommitsOnlyMatchingWireSnapshotAndAdoptsNewBaseline()
    {
        var rig = new Rig();
        var initial = rig.Edit with { ReceiptId = null, OriginalVersion = null, ReceiptNumber = null,
            Lines = [rig.Edit.Lines[0] with { ReceiptLineId = null }] };
        var draft = rig.Draft(draft: initial);
        var attempt = await rig.Service.SubmitAsync(rig.Session, draft, Cancel);
        Assert.Equal(RecoveryStatus.PendingUnknown, attempt.Recovery.Status);
        var staged = await rig.Drafts.ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.Equal("Receipt.Create", staged!.PendingIdentity!.Kind);
        Assert.Equal(initial.Lines[0].LineId, staged.PendingSubmission!.Lines[0].LineId);

        rig.Evidence = new(rig.Pending!, OperationOutcomeState.Committed, 15)
        {
            Receipt = rig.Baseline with { Lines = [rig.Baseline.Lines[0] with { UnitCost = 4m }] }
        };
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await rig.Service.CheckAsync(rig.Session, rig.Draft(staged), Cancel)).Status);
        Assert.NotNull(rig.Pending);

        rig.Evidence = rig.Evidence with { Receipt = rig.Baseline };
        Assert.Equal(RecoveryStatus.Committed, (await rig.Service.CheckAsync(rig.Session, rig.Draft(staged), Cancel)).Status);
        var settled = await rig.Drafts.ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.Equal(15, settled!.ReceiptId);
        Assert.Equal(rig.Baseline.Lines[0].ReceiptLineId, settled.Lines[0].ReceiptLineId);
        Assert.Equal(initial.Lines[0].LineId, settled.Lines[0].LineId);
        Assert.Null(rig.Pending);
        Assert.Equal(1, rig.Dispatches);
    }

    [Fact]
    public async Task CertifiedNotExecutedRequiresExplicitConfirmationAndKeepsOriginalVersion()
    {
        var rig = new Rig();
        var draft = rig.Draft();
        Assert.Equal(RecoveryStatus.PendingUnknown, (await rig.Service.PostAsync(rig.Session, draft, Cancel)).Recovery.Status);
        var pending = rig.Pending!;
        var staged = draft.Saved!;
        var certificate = new RecoveryCertificate(Guid.NewGuid().ToString("D"), "receipt_case",
            "2026-12-03T00:00:00.0000000Z");
        rig.Evidence = new(pending, OperationOutcomeState.CertifiedNotExecuted, Certificate: certificate);
        var checkedResult = await rig.Service.CheckAsync(rig.Session, rig.Draft(staged), Cancel);
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, checkedResult.Status);
        Assert.Equal(pending, rig.Pending);

        rig.BaselineAuthorized = false;
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await rig.Service.ConfirmNotExecutedAsync(rig.Session, rig.Draft(staged), checkedResult, Cancel)).Status);
        Assert.Equal(pending, rig.Pending);

        rig.BaselineAuthorized = true;
        rig.Baseline = rig.Baseline with { Version = "AAAAAAAAAAI=" };
        var confirmation = rig.Draft(staged);
        Assert.Equal(RecoveryStatus.ClearedForNewIntent,
            (await rig.Service.ConfirmNotExecutedAsync(rig.Session, confirmation, checkedResult, Cancel)).Status);
        Assert.Null(rig.Pending);
        var reopened = await new ReceiptDrafts(rig).ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.Equal(staged.OriginalVersion, reopened!.OriginalVersion);
        Assert.True(reopened.NeedsServerReview);
        Assert.False(reopened.IsPosted);
        Assert.Equal(1, rig.Dispatches);

        var localEdit = reopened with { Note = "Sửa sau khi xác nhận" };
        Assert.True(await rig.Drafts.TrySaveAsync(rig.Scope, "receipt:15", reopened, localEdit, Cancel));
        var replay = await rig.Service.PostAsync(rig.Session, rig.Draft(localEdit), Cancel);
        Assert.Equal("GoodsReceipt.ServerReviewRequired", Assert.Single(replay.Errors).Code);
        var save = await rig.Service.SubmitAsync(rig.Session, rig.Draft(localEdit), Cancel);
        Assert.Equal("GoodsReceipt.ServerReviewRequired", Assert.Single(save.Errors).Code);
        Assert.Null(rig.Pending);
        Assert.Equal(1, rig.Dispatches);
    }

    [Fact]
    public async Task DraftRoundTripPreservesIncompleteOfflineTextAndStableIdentityWithoutDispatch()
    {
        var rig = new Rig();
        var edit = rig.Edit with
        {
            Note = "Nhập hàng",
            Lines = [rig.Edit.Lines[0] with { Quantity = "1,", UnitCost = "chưa nhập" }]
        };
        Assert.True(await rig.Drafts.TrySaveAsync(rig.Scope, "receipt:15", null, edit, Cancel));
        var reopened = await new ReceiptDrafts(rig).ReadAsync(rig.Scope, "receipt:15", Cancel);
        Assert.Equal(edit.Lines[0], Assert.Single(reopened!.Lines));
        Assert.Equal(edit.Note, reopened.Note);
        Assert.Equal(edit.OriginalVersion, reopened.OriginalVersion);
        Assert.Null(rig.Pending);
        Assert.Equal(0, rig.Dispatches);
    }

    private sealed class Rig : ISessionClient, IPendingOperationStore, IOperationRecoveryApi, IOperationMutationApi,
        IOperationAdmissionPolicy, IReceiptWriteApi, IReceiptDraftWriteStore, IConditionalLocalDraftStore
    {
        private const string Origin = "https://example.test";
        private const string Profile = "fixture";
        private static readonly string Fingerprint = new('a', 64);
        private LocalDraft? _draft;
        public DraftScope Scope { get; } = new(Origin, Profile, 7);
        public ReceiptDetail Baseline { get; set; } = new(15, "GR0000000015", new DateOnly(2026, 12, 3),
            new(1, "Warehouse", true), new(2, "Employee", true), DocumentStatus.Draft, null, null, "AAAAAAAAAAE=",
            [new(9, 1, 7, 2m, 3m, "P - Product", true)]);
        public SessionSnapshot Session { get; } = new(1, ConnectionProfile.Create(Profile, Origin), new(7, "actor", "Actor"),
            new Dictionary<string, SessionCapabilities>());
        public ReceiptWriteContext Context { get; set; } =
            new(new("web5-resolution-v1", Guid.NewGuid(), 7, null, null), true, true, true);
        public ReceiptEdit Edit { get; }
        public PendingOperation? Pending { get; set; }
        public bool BaselineAuthorized { get; set; } = true;
        public OperationEvidence? Evidence { get; set; }
        public int Reservations { get; private set; }
        public int Dispatches { get; private set; }
        public int Reads { get; private set; }
        public ReceiptDrafts Drafts { get; }
        public ReceiptWriteService Service { get; }
        public WriteRecoveryCoordinator Coordinator { get; }

        public Rig()
        {
            Edit = ReceiptEdit.FromServer(Baseline, System.Globalization.CultureInfo.InvariantCulture);
            Drafts = new(this);
            Coordinator = new(this, this, this, this, this);
            Service = new(this, Coordinator, this);
        }

        public ReceiptDraftWrite Draft(ReceiptEdit? expected = null, ReceiptEdit? draft = null) =>
            new(Scope, "receipt:15", draft ?? expected ?? Edit, expected);

        public SessionSnapshot? Current => Session;
        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public bool TryRunIfCurrent(SessionSnapshot session, Action action)
        {
            if (session != Session)
                return false;
            action();
            return true;
        }

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken) => Task.FromResult(Pending);
        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Receipt dispatch must use paired reservation.");
        public Task<bool> TrySettleAsync(PendingOperation pending, Func<Action, bool> commitIfAuthorized,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Receipt recovery must use paired settlement.");

        public Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
            CancellationToken cancellationToken)
        {
            if (Pending is not null || _draft != expected)
                return Task.FromResult(false);
            Reservations++;
            Pending = pending;
            _draft = staged;
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
            Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken) =>
            Task.FromResult(Pending == pending && _draft == expected && commitIfAuthorized(() =>
            {
                Pending = null;
                _draft = settled;
            }));

        public Task<LocalDraft?> ReadAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken) =>
            Task.FromResult(_draft);
        public Task SaveAsync(LocalDraft draft, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> TrySaveAsync(LocalDraft draft, LocalDraft? expected, CancellationToken cancellationToken)
        {
            if (_draft != expected)
                return Task.FromResult(false);
            _draft = draft;
            return Task.FromResult(true);
        }

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken cancellationToken)
        {
            Assert.Equal(pending, Pending);
            Assert.NotNull(_draft);
            Dispatches++;
            return Task.FromResult<OperationEvidence?>(null);
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Evidence);
        }

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending,
            bool masterFeatureWriteGranted, CancellationToken cancellationToken) => Task.FromResult<SessionSnapshot?>(session);
        public Task<ReceiptWriteContext> ReadReceiptWriteContextAsync(SessionSnapshot session,
            CancellationToken cancellationToken) => Task.FromResult(Context);
        public Task<ReceiptWriteBaseline> ReadReceiptWriteBaselineAsync(SessionSnapshot session, long? receiptId,
            bool posting, CancellationToken cancellationToken) => Task.FromResult(new ReceiptWriteBaseline(BaselineAuthorized,
                receiptId.HasValue ? Baseline : null));

        public string FingerprintReceiptWrite(ReceiptSubmission submission) => Fingerprint;
        public string FingerprintReceiptPost(long receiptId, string originalVersion) => Fingerprint;
        public WriteIntent PrepareReceiptPost(SessionSnapshot session, Guid epoch, long id, string version) =>
            new(Origin, "web5-resolution-v1", epoch, 7, Fingerprint, "Receipt.Post", "POST",
                "/api/v1/goods-receipts/{receiptId}/post", id, "{}"u8, version);
        public WriteIntent PrepareReceiptWrite(SessionSnapshot session, Guid epoch, ReceiptSubmission submission) =>
            submission.ReceiptId is { } id
                ? new(Origin, "web5-resolution-v1", epoch, 7, Fingerprint, "Receipt.Update", "PUT",
                    "/api/v1/goods-receipts/{receiptId}/draft", id, "{}"u8, submission.OriginalVersion)
                : new(Origin, "web5-resolution-v1", epoch, 7, Fingerprint, "Receipt.Create", "POST",
                    "/api/v1/goods-receipts", null, "{}"u8, null);
    }
}
