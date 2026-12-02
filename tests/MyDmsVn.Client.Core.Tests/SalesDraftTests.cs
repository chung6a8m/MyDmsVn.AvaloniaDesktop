using System.Globalization;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class SalesDraftTests
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    [Fact]
    public void DuplicateProductsKeepIndependentIdentityAndSubmittedValidationFollowsOrder()
    {
        var first = Line("1,2500", "2,0000");
        var second = Line("0,0001", "0,5000");
        var gift = Line("2", "3") with { IsGift = true };
        var edit = Edit(first, second, gift);
        Assert.Empty(edit.Validate(out var submitted));
        var snapshot = Assert.IsType<SalesSubmission>(submitted);
        Assert.Equal(2.5001m, edit.PreviewTotal);
        Assert.Equal([first.LineId, second.LineId, gift.LineId], snapshot.Lines.Select(line => line.LineId));
        Assert.All(snapshot.Lines, line => Assert.Equal(104, line.ProductId));

        edit = edit with { Lines = [gift, second] };
        var errors = snapshot.MapErrors(new ClientApiError("ValidationError", "Invalid",
            [new("Validation.PrecisionScale", "Invalid quantity", "lines[1].qty")], null));
        var error = Assert.Single(errors);
        Assert.Equal(second.LineId, error.LineId);
        Assert.Equal("qty", error.Field);
        Assert.Equal(2.5001m, snapshot.PreviewTotal);
        Assert.Equal(0.0001m, edit.PreviewTotal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0,00001")]
    [InlineData("1.000,25")]
    [InlineData("100000000000000,0000")]
    [InlineData("1,")]
    [InlineData("1e0")]
    public void InvalidQuantityRemainsRawAndCannotBeSubmitted(string quantity)
    {
        var edit = Edit(Line(quantity, "2"));
        Assert.Null(edit.PreviewTotal);
        Assert.Equal(quantity, edit.Lines[0].Quantity);
        Assert.Equal("qty", Assert.Single(edit.Validate(out var submission)).Field);
        Assert.Null(submission);
    }

    [Fact]
    public void CommitOnlyAdoptsExactSubmittedLineIdsAndPreservesLaterRawEdits()
    {
        var first = Line("1,25", "2");
        var second = Line("2", "3") with { IsGift = true };
        var edit = Edit(first, second);
        Assert.Empty(edit.Validate(out var snapshot));
        var added = Line("4", "1");
        var current = edit with { Lines = [second with { Quantity = "2," }, added], Note = "sửa tiếp" };
        var server = new SaleDetail(97, "SA0000000097", edit.SaleDate!.Value, Ref(101), Ref(102), Ref(103),
            DocumentStatus.Draft, null, null, "AAAAAAAAAAE=",
            [ResultLine(82, 1, 1.25m, 2m), ResultLine(83, 2, 2m, 3m, true)], 2.5m, null, null);

        Assert.Null(SalesEdit.ApplyCommitted(current, snapshot!, server with { Lines = server.Lines.Reverse().ToArray() }));
        var committed = Assert.IsType<SalesEdit>(SalesEdit.ApplyCommitted(current, snapshot!, server));
        Assert.Equal(97, committed.SaleId);
        Assert.Equal("AAAAAAAAAAE=", committed.OriginalVersion);
        Assert.Equal("sửa tiếp", committed.Note);
        Assert.Equal("2,", committed.Lines[0].Quantity);
        Assert.Equal(83, committed.Lines[0].SaleLineId);
        Assert.Equal(added, committed.Lines[1]);
    }

    [Fact]
    public async Task LostAckUsesDurableDraftCorrelationAndNeverDispatchesAgain()
    {
        var hub = new WriteHub();
        var ct = TestContext.Current.CancellationToken;
        var edit = Edit(Line("1,25", "2"));
        Assert.Empty(edit.Validate(out var submission));
        var store = new DraftMemory();
        var scope = new DraftScope("https://example.test", "fixture", 7);
        var local = new SalesDrafts(store);
        int persisted = 0;
        var result = await hub.Service.SubmitAsync(hub.Session, submission!, ct, persistSubmission: async (identity, token) =>
        {
            Assert.Null(hub.Pending);
            Assert.True(await local.TrySaveAsync(scope, "sales:1", null,
                edit with { PendingIdentity = identity, PendingSubmission = submission }, token));
            persisted++;
            hub.CanDispatch = true;
        });
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.Equal(1, persisted);
        Assert.Equal(1, hub.DispatchCount);
        Assert.NotNull(hub.Pending);

        var reopened = Assert.IsType<SalesEdit>(await new SalesDrafts(store).ReadAsync(scope, "sales:1", ct));
        var identity = Assert.IsType<PendingOperation>(reopened.PendingIdentity);
        Assert.Equal(hub.Pending, identity);
        Assert.Equal("1,25", reopened.Lines[0].Quantity);
        Assert.Equal(submission!.Lines, reopened.PendingSubmission!.Lines);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await hub.Service.CheckAsync(hub.Session, identity, submission!, ct)).Status);
        var replay = await hub.Service.SubmitAsync(hub.Session, submission, ct);
        Assert.Equal(RecoveryStatus.PendingUnknown, replay.Recovery.Status);
        Assert.Equal(1, hub.DispatchCount);

        var exact = Server();
        hub.Outcome = new(identity with { Fingerprint = new string('b', 64) }, OperationOutcomeState.Committed, exact.SaleId)
            { Sale = exact };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await hub.Service.CheckAsync(hub.Session, identity, submission!, ct)).Status);
        Assert.Equal(identity, hub.Pending);

        hub.Outcome = hub.Outcome with { Identity = identity };
        var committed = await hub.Service.CheckAsync(hub.Session, identity, submission!, ct);
        Assert.Equal(RecoveryStatus.Committed, committed.Status);
        Assert.Equal(exact, committed.Sale);
        Assert.Null(hub.Pending);
        var afterRestart = await hub.NewService().CheckAsync(hub.Session, identity, submission!, ct);
        Assert.Equal(RecoveryStatus.Committed, afterRestart.Status);
        Assert.Equal(1, hub.DispatchCount);
        Assert.NotNull(SalesEdit.ApplyCommitted(reopened, reopened.PendingSubmission, exact));

        hub.Outcome = null;
        Assert.Equal(RecoveryStatus.SettledResultUnavailable, (await hub.Service.CheckAsync(hub.Session, identity, submission!, ct)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MismatchingCommittedSaleNeverReleasesTheOriginFence(bool lostAck)
    {
        var hub = new WriteHub { CanDispatch = true };
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty(Edit(Line("1,25", "2")).Validate(out var submitted));
        var exact = Server();
        var mismatched = exact with { Lines = [ResultLine(82, 1, 2m, 2m)], TotalAmount = 4m };
        PendingOperation? identity = null;
        var submittedResult = await hub.Service.SubmitAsync(hub.Session, submitted!, ct,
            persistSubmission: (operation, _) =>
            {
                identity = operation;
                if (!lostAck)
                    hub.Ack = new(operation, OperationOutcomeState.Committed, exact.SaleId) { Sale = mismatched };
                return Task.CompletedTask;
            });
        Assert.Equal(RecoveryStatus.PendingUnknown, submittedResult.Recovery.Status);
        Assert.Equal(identity, hub.Pending);
        var expected = Assert.IsType<PendingOperation>(identity);

        hub.Outcome = new(expected, OperationOutcomeState.Committed, exact.SaleId) { Sale = mismatched };
        Assert.Equal(RecoveryStatus.OutsideFeature, (await hub.Coordinator.CheckAsync(hub.Session, ct)).Status);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await hub.NewService().CheckAsync(hub.Session, expected, submitted!, ct)).Status);
        Assert.Equal(expected, hub.Pending);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await hub.Service.SubmitAsync(hub.Session, submitted!, ct)).Recovery.Status);
        Assert.Equal(1, hub.DispatchCount);

        // A different local snapshot cannot validate the original fingerprint,
        // even if its contents happen to agree with the wrong server result.
        Assert.Empty((Edit(Line("1,25", "2")) with { Note = "different submission" }).Validate(out var otherSubmission));
        hub.Outcome = hub.Outcome with { Sale = exact with { Note = otherSubmission!.Note } };
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await hub.NewService().CheckAsync(hub.Session, expected, otherSubmission, ct)).Status);
        Assert.Equal(expected, hub.Pending);

        hub.Outcome = hub.Outcome with { Sale = exact };
        Assert.Equal(RecoveryStatus.Committed, (await hub.NewService().CheckAsync(hub.Session, expected, submitted!, ct)).Status);
        Assert.Null(hub.Pending);
        hub.Outcome = hub.Outcome with { Sale = mismatched };
        Assert.Equal(RecoveryStatus.SettledResultUnavailable,
            (await hub.NewService().CheckAsync(hub.Session, expected, submitted!, ct)).Status);
        Assert.Equal(1, hub.DispatchCount);
    }

    [Fact]
    public async Task LegacyWeb4SaleRemainsRecoverableWithoutAnAd04aDraft()
    {
        var hub = new WriteHub();
        var ct = TestContext.Current.CancellationToken;
        var legacy = new PendingOperation("https://example.test", "web4-v1", hub.Epoch, hub.Session.Identity.UserId,
            Guid.NewGuid(), new string('a', 64), "Sales.Create", "POST", "/api/v1/sales-receipts", null);
        Assert.True(await hub.TryReserveAsync(legacy, ct));
        var sale = Server();
        hub.Outcome = new(legacy, OperationOutcomeState.Committed, sale.SaleId) { Sale = sale };

        Assert.Equal(RecoveryStatus.Committed, (await hub.Coordinator.CheckAsync(hub.Session, ct)).Status);
        Assert.Null(hub.Pending);
        Assert.Equal(0, hub.DispatchCount);
    }

    [Fact]
    public async Task StaleOriginalVersionAndLocalStorageFailureNeverReserveOrDispatch()
    {
        var hub = new WriteHub { Baseline = Server() };
        var ct = TestContext.Current.CancellationToken;
        var edit = SalesEdit.FromServer(hub.Baseline with { Version = "AAAAAAAAAAI=" }, Vietnamese);
        Assert.Empty(edit.Validate(out var submission));
        var stale = await hub.Service.SubmitAsync(hub.Session, submission!, ct);
        Assert.Equal("SalesReceipt.ConcurrencyConflict", Assert.Single(stale.Errors).Code);
        Assert.Null(hub.Pending);
        Assert.Equal(0, hub.DispatchCount);

        edit = SalesEdit.FromServer(hub.Baseline, Vietnamese);
        Assert.Empty(edit.Validate(out submission));
        var storeFailure = await hub.Service.SubmitAsync(hub.Session, submission!, ct,
            persistSubmission: (_, _) => throw new IOException("Synthetic local write failure"));
        Assert.Equal(RecoveryStatus.StorageUnavailable, storeFailure.Recovery.Status);
        Assert.Null(hub.Pending);
        Assert.Equal(0, hub.DispatchCount);
    }

    [Fact]
    public async Task CertifiedDecisionRequiresAnExplicitConfirmationWithAFreshAuthorizedRead()
    {
        var hub = new WriteHub { Baseline = Server(), CanDispatch = true };
        var ct = TestContext.Current.CancellationToken;
        var edit = SalesEdit.FromServer(hub.Baseline, Vietnamese);
        Assert.Empty(edit.Validate(out var submission));
        Assert.Equal(RecoveryStatus.PendingUnknown, (await hub.Service.SubmitAsync(hub.Session, submission!, ct)).Recovery.Status);
        var identity = Assert.IsType<PendingOperation>(hub.Pending);
        var certificate = new RecoveryCertificate(Guid.NewGuid().ToString("D"), "case_04a", "2026-12-02T01:00:00.0000000Z");
        hub.Outcome = new(identity, OperationOutcomeState.CertifiedNotExecuted, Certificate: certificate);
        var review = await hub.Service.CheckAsync(hub.Session, identity, submission!, ct);
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, review.Status);
        Assert.Equal(identity, hub.Pending);

        hub.Baseline = null;
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await hub.Service.ConfirmNotExecutedAsync(hub.Session, identity, review, ct)).Status);
        Assert.Equal(identity, hub.Pending);

        hub.Baseline = Server() with { Status = DocumentStatus.Posted, Version = "AAAAAAAAAAI=" };
        Assert.Equal(RecoveryStatus.ClearedForNewIntent,
            (await hub.Service.ConfirmNotExecutedAsync(hub.Session, identity, review, ct)).Status);
        Assert.Null(hub.Pending);
        Assert.Equal(1, hub.DispatchCount);
    }

    [Fact]
    public async Task OfflineDraftRoundTripsIncompleteRawAndRejectsMismatchedBaseline()
    {
        var ct = TestContext.Current.CancellationToken;
        var storage = new DraftMemory();
        var drafts = new SalesDrafts(storage);
        var scope = new DraftScope("https://example.test", "fixture", 7);
        var line = Line("1,", "");
        var edit = Edit(line) with { SaleDate = null, Note = null };
        Assert.True(await drafts.TrySaveAsync(scope, "sales:raw", null, edit, ct));
        var reopened = Assert.IsType<SalesEdit>(await new SalesDrafts(storage).ReadAsync(scope, "sales:raw", ct));
        Assert.Equal(line, Assert.Single(reopened.Lines));
        Assert.Null(reopened.Note);
        Assert.Equal(Vietnamese.Name, reopened.CultureName);
        Assert.Null(reopened.PreviewTotal);

        Assert.True(await drafts.TrySaveAsync(scope, "sales:raw", reopened, reopened with { Note = "mới" }, ct));
        Assert.False(await drafts.TrySaveAsync(scope, "sales:raw", reopened, reopened with { Note = "cũ" }, ct));
        storage.Draft = storage.Draft! with { ServerVersion = "AAAAAAAAAAE=" };
        await Assert.ThrowsAsync<IOException>(() => drafts.ReadAsync(scope, "sales:raw", ct));
    }

    [Theory]
    [InlineData("denied", "MissingPermission")]
    [InlineData("posted", "SalesReceipt.DraftRequired")]
    [InlineData("stale", "SalesReceipt.ConcurrencyConflict")]
    [InlineData("invalid-version", "Sales.InvalidRowVersion")]
    public async Task PostPreflightNeverReservesWhenAdmissionFails(string scenario, string code)
    {
        var hub = new WriteHub
        {
            Baseline = Server() with { Status = scenario == "posted" ? DocumentStatus.Posted : DocumentStatus.Draft },
            CanPost = scenario != "denied",
        };
        var version = scenario switch
        {
            "stale" => "AAAAAAAAAAI=",
            "invalid-version" => "invalid",
            _ => Server().Version,
        };
        var result = await hub.NewPostService().SubmitAsync(hub.Session, 97, version, TestContext.Current.CancellationToken,
            draft: hub.ForPost(version));
        Assert.Equal(RecoveryStatus.AdmissionRejected, result.Recovery.Status);
        Assert.Equal(code, Assert.Single(result.Errors).Code);
        Assert.Null(hub.Pending);
        Assert.Equal(0, hub.DispatchCount);
    }

    [Fact]
    public async Task PostRestartRequiresExactResultAndDoesNotResend()
    {
        var token = TestContext.Current.CancellationToken;
        var scope = new DraftScope("https://example.test", "fixture", 7);
        var storage = new DraftMemory();
        var hub = new WriteHub { Baseline = Server(), CanPost = true, CanDispatch = true, PairDraft = storage };
        var drafts = new SalesDrafts(storage);
        var edit = SalesEdit.FromServer(Server(), Vietnamese);
        const string key = "sales:97";

        var result = await hub.NewPostService().SubmitAsync(hub.Session, 97, Server().Version, token,
            draft: new(scope, key, edit, null));
        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        var reopened = Assert.IsType<SalesEdit>(await new SalesDrafts(storage).ReadAsync(scope, key, token));
        var pending = Assert.IsType<PendingOperation>(reopened.PendingIdentity);
        Assert.Equal(hub.Pending, pending);
        Assert.Null(reopened.PendingSubmission);
        var service = hub.NewPostService();
        SalesPostDraft OpenDraft() => new(scope, key, reopened, reopened);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await service.CheckAsync(hub.Session, pending, Server().Version, token, draft: OpenDraft())).Status);
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await service.SubmitAsync(hub.Session, 97, Server().Version, token, draft: new(scope, key, edit, null))).Recovery.Status);

        var receipt = new SalesPostReceipt(97, DateTimeOffset.UnixEpoch.AddDays(20_000), "AAAAAAAAAAI=");
        hub.Outcome = new(pending, OperationOutcomeState.Committed, 97) { SalesPost = receipt with { SaleId = 98 } };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await service.CheckAsync(hub.Session, pending, Server().Version, token, draft: OpenDraft())).Status);
        hub.Outcome = new(pending with { DeploymentEpoch = Guid.NewGuid() }, OperationOutcomeState.Committed, 97)
            { SalesPost = receipt };
        Assert.Equal(RecoveryStatus.PendingUnknown, (await service.CheckAsync(hub.Session, pending, Server().Version, token, draft: OpenDraft())).Status);
        Assert.Equal(pending, hub.Pending);

        hub.Outcome = hub.Outcome with { Identity = pending };
        var reads = hub.OutcomeReads;
        Assert.Equal(RecoveryStatus.OutsideFeature, (await hub.Coordinator.CheckAsync(hub.Session, token)).Status);
        Assert.Equal(reads, hub.OutcomeReads);
        Assert.Equal(pending, hub.Pending);
        Assert.Equal(RecoveryStatus.Incompatible,
            (await service.CheckAsync(hub.Session, pending, "AAAAAAAAAAQ=", token, draft: OpenDraft())).Status);
        Assert.Equal(reads, hub.OutcomeReads);
        Assert.Equal(pending, hub.Pending);
        hub.SettlementFailure = true;
        Assert.Equal(RecoveryStatus.StorageUnavailable,
            (await service.CheckAsync(hub.Session, pending, Server().Version, token, draft: OpenDraft())).Status);
        Assert.Equal(pending, hub.Pending);
        Assert.False((await drafts.ReadAsync(scope, key, token))!.IsPosted);

        hub.SettlementFailure = false;
        var settlingDraft = OpenDraft();
        var settled = await service.CheckAsync(hub.Session, pending, Server().Version, token, draft: settlingDraft);
        Assert.Equal(RecoveryStatus.Committed, settled.Status);
        Assert.Equal(receipt, settled.SalesPost);
        Assert.Null(hub.Pending);
        Assert.True(settlingDraft.Saved!.IsPosted);
        hub.Outcome = null;
        var durable = Assert.IsType<SalesEdit>(await new SalesDrafts(storage).ReadAsync(scope, key, token));
        Assert.True(durable.IsPosted);
        Assert.Null(durable.PendingIdentity);
        Assert.Equal(receipt.Version, durable.OriginalVersion);
        Assert.Equal(1, hub.DispatchCount);
    }

    [Fact]
    public async Task PostCertificateRequiresFreshAuthorizedBaselineAndDoesNotDispatch()
    {
        var hub = new WriteHub { Baseline = Server(), CanPost = true, CanDispatch = true };
        var token = TestContext.Current.CancellationToken;
        var post = hub.NewPostService();
        await post.SubmitAsync(hub.Session, 97, Server().Version, token, draft: hub.ForPost());
        var pending = Assert.IsType<PendingOperation>(hub.Pending);
        var staged = Assert.IsType<SalesEdit>(await hub.ReadPostDraftAsync(token));
        SalesPostDraft OpenDraft() => hub.ForPost(saved: staged);
        hub.Outcome = new(pending, OperationOutcomeState.CertifiedNotExecuted,
            Certificate: new(Guid.NewGuid().ToString("D"), "case_ad04b", "2026-12-02T01:00:00.0000000Z"));
        var reviewed = await post.CheckAsync(hub.Session, pending, Server().Version, token, draft: OpenDraft());
        Assert.Equal(RecoveryStatus.CertifiedNotExecuted, reviewed.Status);
        Assert.Equal(pending, hub.Pending);

        var reads = hub.OutcomeReads;
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await post.ConfirmNotExecutedAsync(hub.Session, pending, "AAAAAAAAAAQ=", reviewed, token, draft: OpenDraft())).Status);
        Assert.Equal(reads, hub.OutcomeReads);
        Assert.Equal(pending, hub.Pending);

        hub.CanPost = false;
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await post.ConfirmNotExecutedAsync(hub.Session, pending, Server().Version, reviewed, token, draft: OpenDraft())).Status);
        Assert.Equal(pending, hub.Pending);

        hub.CanPost = true;
        hub.Baseline = Server() with { Version = "AAAAAAAAAAI=" };
        Assert.Equal(RecoveryStatus.ClearedForNewIntent,
            (await post.ConfirmNotExecutedAsync(hub.Session, pending, Server().Version, reviewed, token, draft: OpenDraft())).Status);
        Assert.Null(hub.Pending);
        Assert.Equal(1, hub.DispatchCount);
        Assert.Equal("SalesReceipt.ConcurrencyConflict",
            Assert.Single((await post.SubmitAsync(hub.Session, 97, Server().Version, token, draft: hub.ForPost())).Errors).Code);
        Assert.Equal(1, hub.DispatchCount);
    }

    [Fact]
    public async Task PostCancellationAfterDurableReservationCannotProveRollback()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var hub = new WriteHub { Baseline = Server(), CanPost = true, OnReserve = cancel.Cancel };
        var reservation = new WriteReservation();

        var sent = await hub.NewPostService().SubmitAsync(hub.Session, 97, Server().Version,
            cancel.Token, reservation, draft: hub.ForPost());
        var pending = Assert.IsType<PendingOperation>(hub.Pending);
        Assert.Equal(pending.OperationId, reservation.ReservedOperationId);
        Assert.Equal(RecoveryStatus.PendingUnknown, sent.Recovery.Status);
        Assert.Equal(0, hub.DispatchCount);

        var token = TestContext.Current.CancellationToken;
        var reopened = hub.NewPostService();
        var saved = Assert.IsType<SalesEdit>(await hub.ReadPostDraftAsync(token));
        Assert.Equal(pending, saved.PendingIdentity);
        Assert.Equal(RecoveryStatus.DifferentActor,
            (await reopened.CheckAsync(hub.Session, pending with { ActorUserId = 8 }, Server().Version, token, draft: hub.ForPost(saved: saved))).Status);
        Assert.Equal(RecoveryStatus.PendingUnknown, (await reopened.CheckAsync(hub.Session, pending, Server().Version, token, draft: hub.ForPost(saved: saved))).Status);
        Assert.Equal(RecoveryStatus.PendingUnknown,
            (await reopened.SubmitAsync(hub.Session, 97, Server().Version, token, draft: hub.ForPost())).Recovery.Status);
        Assert.Equal(pending, hub.Pending);
        Assert.Equal(0, hub.DispatchCount);
    }

    [Fact]
    public async Task PostServerBusinessErrorPreservesCodesAndKeepsReservation()
    {
        var hub = new WriteHub
        {
            Baseline = Server(), CanPost = true, CanDispatch = true,
            DispatchError = new ClientApiException(ApiFailure.Application, httpStatus: 400,
                error: new ClientApiError("ValidationError", "Synthetic error",
                    [new("SalesReceipt.InsufficientStock", "Synthetic detail", "Request.Lines"),
                        new("SalesReceipt.InsufficientStock", "Duplicate detail", "Request.Lines")], null)),
        };
        var token = TestContext.Current.CancellationToken;
        var result = await hub.NewPostService().SubmitAsync(hub.Session, 97, Server().Version, token, draft: hub.ForPost());

        Assert.Equal(RecoveryStatus.PendingUnknown, result.Recovery.Status);
        Assert.Equal(["ValidationError", "SalesReceipt.InsufficientStock"], result.Errors.Select(error => error.Code));
        Assert.NotNull(hub.Pending);
        Assert.Equal(1, hub.DispatchCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostFailureAtPairedReserveDoesNotSendOrLeaveAStagedDraft(bool cancelled)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var token = TestContext.Current.CancellationToken;
        var storage = new DraftMemory();
        var hub = new WriteHub
        {
            Baseline = Server(), CanPost = true, PairDraft = storage,
            BeforePairCommit = cancelled ? cancel.Cancel : () => throw new IOException("Synthetic failure before commit.")
        };
        var scope = new DraftScope("https://example.test", "fixture", 7);
        const string key = "sales:97";
        var edit = SalesEdit.FromServer(Server(), Vietnamese);
        var drafts = new SalesDrafts(storage);
        Assert.True(await drafts.TrySaveAsync(scope, key, null, edit, token));
        var pair = new SalesPostDraft(scope, key, edit, edit);

        var service = hub.NewPostService();
        Assert.Equal("Sales.PostDraftUnavailable", Assert.Single(
            (await service.SubmitAsync(hub.Session, 97, Server().Version, token)).Errors).Code);
        var wrongProfile = new SalesPostDraft(scope with { Profile = "other" }, key, edit, edit);
        Assert.Equal("Sales.PostDraftUnavailable", Assert.Single(
            (await service.SubmitAsync(hub.Session, 97, Server().Version, token, draft: wrongProfile)).Errors).Code);
        if (cancelled)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.SubmitAsync(hub.Session, 97, Server().Version, cancel.Token, draft: pair));
        else
            Assert.Equal(RecoveryStatus.StorageUnavailable,
                (await service.SubmitAsync(hub.Session, 97, Server().Version, cancel.Token, draft: pair)).Recovery.Status);

        Assert.Null(pair.Saved);
        Assert.Null(hub.Pending);
        var reopened = Assert.IsType<SalesEdit>(await new SalesDrafts(storage).ReadAsync(scope, key, token));
        Assert.Null(reopened.PendingIdentity);
        Assert.Equal(Server().Version, reopened.OriginalVersion);
        Assert.Equal(0, hub.DispatchCount);
    }

    private static SaleDetail Server() => new(97, "SA0000000097", new DateOnly(2024, 2, 29),
        Ref(101), Ref(102), Ref(103), DocumentStatus.Draft, null, null, "AAAAAAAAAAE=",
        [ResultLine(82, 1, 1.25m, 2m)], 2.5m, null, null);

    private sealed class DraftMemory : IConditionalLocalDraftStore
    {
        public LocalDraft? Draft { get; set; }
        public Task<LocalDraft?> ReadAsync(DraftScope scope, string key, CancellationToken ct) => Task.FromResult(Draft);
        public Task SaveAsync(LocalDraft draft, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TrySaveAsync(LocalDraft draft, LocalDraft? expected, CancellationToken ct)
        {
            if (Draft != expected)
                return Task.FromResult(false);
            Draft = draft;
            return Task.FromResult(true);
        }
        public Task DeleteAsync(DraftScope scope, string key, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class WriteHub : ISalesWriteApi, ISalesPostApi, ISessionClient, IPendingOperationStore, ISalesPostDraftStore,
        IOperationRecoveryApi, IOperationMutationApi, IOperationAdmissionPolicy
    {
        public WriteHub() => Service = NewService();

        public SalesDraftService Service { get; }
        public Guid Epoch { get; } = Guid.NewGuid();
        public PendingOperation? Pending { get; private set; }
        public SaleDetail? Baseline { get; set; }
        public OperationEvidence? Outcome { get; set; }
        public OperationEvidence? Ack { get; set; }
        public ClientApiException? DispatchError { get; init; }
        public DraftMemory PairDraft { get; init; } = new();
        public Action? BeforePairCommit { get; init; }
        public bool SettlementFailure { get; set; }
        public Action? OnReserve { get; init; }
        public bool CanPost { get; set; }
        public bool CanDispatch { get; set; }
        public int DispatchCount { get; private set; }
        public int OutcomeReads { get; private set; }

        public SessionSnapshot Session { get; } = new(1, ConnectionProfile.Create("fixture", "https://example.test"),
            new(7, "actor", "Actor"), new Dictionary<string, SessionCapabilities>());
        public SessionSnapshot? Current => Session;
        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public WriteRecoveryCoordinator Coordinator => new(this, this, this, this, this);
        public SalesDraftService NewService() => new(this, Coordinator);

        public Task<SalesWriteContext> ReadSalesWriteContextAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult(new SalesWriteContext(new("web5-resolution-v1", Epoch, session.Identity.UserId, null, null), true, true));
        public Task<SalesWriteBaseline> ReadSalesWriteBaselineAsync(SessionSnapshot session, long? id, CancellationToken ct) =>
            Task.FromResult(new SalesWriteBaseline(true, Baseline));
        public string FingerprintSalesWrite(SalesSubmission submission) => new(submission.Note is null ? 'a' : 'b', 64);

        public WriteIntent PrepareSalesWrite(SessionSnapshot session, Guid epoch, SalesSubmission submission) => submission.SaleId is { } id
            ? new("https://example.test", "web5-resolution-v1", epoch, 7, FingerprintSalesWrite(submission),
                "Sales.Update", "PUT", "/api/v1/sales-receipts/{saleId}/draft", id, "{}"u8, submission.OriginalVersion)
            : new("https://example.test", "web5-resolution-v1", epoch, 7, FingerprintSalesWrite(submission),
                "Sales.Create", "POST", "/api/v1/sales-receipts", null, "{}"u8, null);

        private static readonly DraftScope PostScope = new("https://example.test", "fixture", 7);
        private const string PostKey = "sales:97";

        public SalesPostService NewPostService() => new(this, Coordinator, this);

        public SalesPostDraft ForPost(string? version = null, SalesEdit? saved = null) =>
            new(PostScope, PostKey,
                saved ?? SalesEdit.FromServer(Server() with { Version = version ?? Server().Version }, Vietnamese), saved);

        public Task<SalesEdit?> ReadPostDraftAsync(CancellationToken ct) =>
            new SalesDrafts(PairDraft).ReadAsync(PostScope, PostKey, ct);

        public Task<SalesWriteContext> ReadSalesPostContextAsync(SessionSnapshot session, CancellationToken ct) =>
            Task.FromResult(new SalesWriteContext(new("web5-resolution-v1", Epoch, session.Identity.UserId, null, null),
                true, false, CanPost));

        public Task<SalesWriteBaseline> ReadSalesPostBaselineAsync(SessionSnapshot session, long id, CancellationToken ct) =>
            Task.FromResult(new SalesWriteBaseline(CanPost, Baseline));

        public string FingerprintSalesPost(long saleId, string originalVersion) =>
            new(originalVersion == Server().Version ? 'c' : 'd', 64);

        public WriteIntent PrepareSalesPost(SessionSnapshot session, Guid epoch, long saleId, string originalVersion) =>
            new("https://example.test", "web5-resolution-v1", epoch, session.Identity.UserId, FingerprintSalesPost(saleId, originalVersion),
                "Sales.Post", "POST", "/api/v1/sales-receipts/{saleId}/post", saleId, "{}"u8, originalVersion);

        public Task<PendingOperation?> ReadAsync(string origin, CancellationToken ct) => Task.FromResult(Pending);
        public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken ct)
        {
            Assert.Null(Pending);
            Pending = pending;
            OnReserve?.Invoke();
            return Task.FromResult(true);
        }
        public Task<bool> TrySettleAsync(PendingOperation pending, Func<Action, bool> authorize, CancellationToken ct) =>
            Task.FromResult(Pending == pending && authorize(() => Pending = null));
        public Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected, CancellationToken ct)
        {
            if (Pending is not null || PairDraft.Draft != expected)
                return Task.FromResult(false);
            BeforePairCommit?.Invoke();
            ct.ThrowIfCancellationRequested();
            PairDraft.Draft = staged;
            Pending = pending;
            OnReserve?.Invoke();
            return Task.FromResult(true);
        }

        public Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
            Func<Action, bool> authorize, CancellationToken ct)
        {
            if (SettlementFailure)
                throw new IOException("Synthetic settlement failure.");
            return Task.FromResult(Pending == pending && PairDraft.Draft == expected && authorize(() =>
            {
                PairDraft.Draft = settled;
                Pending = null;
            }));
        }

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending, CancellationToken ct)
        {
            OutcomeReads++;
            return Task.FromResult(Outcome);
        }
        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> requestBody, string? originalRowVersion, CancellationToken ct)
        {
            Assert.True(CanDispatch);
            Assert.Equal(Pending, pending);
            DispatchCount++;
            return Ack is { } ack ? Task.FromResult<OperationEvidence?>(ack) : throw DispatchError ?? new ClientApiException(ApiFailure.Timeout);
        }
        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending, bool masterWriteGranted,
            CancellationToken ct) => Task.FromResult<SessionSnapshot?>(Session);
        public bool TryRunIfCurrent(SessionSnapshot session, Action action)
        {
            if (session != Session)
                return false;
            action();
            return true;
        }
        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string name, string password, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task LogoutAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private static SalesEdit Edit(params SalesRawLine[] lines) =>
        new(new DateOnly(2024, 2, 29), 101, 102, 103, null, Vietnamese.Name, lines);

    private static SalesRawLine Line(string quantity, string price) =>
        new(Guid.NewGuid(), null, 104, "SP104", "Sản phẩm", "cái", quantity, price, false);

    private static DocumentReference Ref(int id) => new(id, $"Fixture {id}", true);

    private static SaleLine ResultLine(long id, int number, decimal qty, decimal price, bool gift = false) =>
        new(id, number, 104, "cái", qty, price, gift, gift ? 0m : decimal.Round(qty * price, 4), null, null, "SP104", true);
}
