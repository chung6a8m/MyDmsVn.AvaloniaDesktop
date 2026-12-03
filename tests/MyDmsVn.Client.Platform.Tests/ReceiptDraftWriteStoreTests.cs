using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.Drafts;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    [Fact]
    public async Task ReceiptCreateCanAdoptServerIdentityAtomicallyWithExactSlotRemoval()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, _) = PostStore(directory.Path);
        var store = new SqliteReceiptDraftWriteStore(journal, drafts);
        var pending = NewReceiptOperation("Receipt.Create", "POST", "/api/v1/goods-receipts", null);
        var stage = new LocalDraft(new(pending.Origin, "fixture", pending.ActorUserId), "receipt:new", "staged", null, null);
        var settled = stage with { RawContent = "committed", ServerId = "9007199254740993", ServerVersion = "AAAAAAAAAAE=" };

        Assert.True(await store.TryReserveAsync(pending, stage, null, Cancel));
        Assert.False(await store.TrySettleAsync(pending, settled, stage with { RawContent = "another edit" }, Commit, Cancel));
        Assert.Equal(pending, await journal.ReadAsync(pending.Origin, Cancel));
        Assert.True(await store.TrySettleAsync(pending, settled, stage, Commit, Cancel));

        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Equal(settled, await newDrafts.ReadAsync(stage.Scope, stage.DocumentKey, Cancel));
        Assert.Null(await newJournal.ReadAsync(pending.Origin, Cancel));
    }

    [Fact]
    public async Task ReceiptPostSettlementFaultLeavesBothDraftAndExactPending()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, _) = PostStore(directory.Path);
        var store = new SqliteReceiptDraftWriteStore(journal, drafts);
        var pending = NewReceiptOperation("Receipt.Post", "POST", "/api/v1/goods-receipts/{receiptId}/post", 15);
        var stage = new LocalDraft(new(pending.Origin, "fixture", pending.ActorUserId), "receipt:15", "staged", "15", "AAAAAAAAAAE=");
        Assert.True(await store.TryReserveAsync(pending, stage, null, Cancel));
        using (var connection = OpenPostDrafts(directory.Path))
        {
            Execute(connection, """
                CREATE TRIGGER refuse_receipt_settlement BEFORE UPDATE ON local_drafts
                BEGIN SELECT RAISE(ABORT, 'injected draft failure'); END
                """);
        }

        await Assert.ThrowsAsync<IOException>(() => store.TrySettleAsync(pending,
            stage with { RawContent = "posted" }, stage, Commit, Cancel));
        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Equal(stage, await newDrafts.ReadAsync(stage.Scope, stage.DocumentKey, Cancel));
        Assert.Equal(pending, await newJournal.ReadAsync(pending.Origin, Cancel));
    }

    private static PendingOperation NewReceiptOperation(string kind, string method, string route, long? target) =>
        PostOperation() with { Kind = kind, Method = method, RouteScope = route, TargetId = target };
}
