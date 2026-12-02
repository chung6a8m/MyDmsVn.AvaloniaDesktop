using System.Diagnostics;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    private const string PostJournalDirectory = "pending # + é";
    private const string PostDraftDirectory = "drafts # + é";
    private const string DraftFileName = "drafts.sqlite3";

    [Fact]
    public async Task DraftWriteFailureRollsBackAtomicPostReservation()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var baseline = PostDraft(pending);
        var staged = PostStage(pending);
        await drafts.SaveAsync(baseline, Cancel);
        using (var connection = OpenPostDrafts(directory.Path))
        {
            Execute(connection, """
                CREATE TRIGGER refuse_post_stage BEFORE INSERT ON local_drafts
                BEGIN SELECT RAISE(ABORT, 'injected draft failure'); END
                """);
        }

        await Assert.ThrowsAsync<IOException>(() => store.TryReserveAsync(pending, staged, baseline, Cancel));
        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Null(await newJournal.ReadAsync(pending.Origin, Cancel));
        Assert.Equal(baseline, await newDrafts.ReadAsync(baseline.Scope, baseline.DocumentKey, Cancel));
        Assert.True(await journal.TryReserveAsync(Operation(2), Cancel));
    }

    [Fact]
    public async Task DraftWriteFailureCannotDeleteExactPostReservation()
    {
        using var directory = new ScratchDirectory();
        var (_, _, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var staged = PostStage(pending);
        Assert.True(await store.TryReserveAsync(pending, staged, null, Cancel));
        using (var connection = OpenPostDrafts(directory.Path))
        {
            Execute(connection, """
                CREATE TRIGGER refuse_post_receipt BEFORE UPDATE ON local_drafts
                BEGIN SELECT RAISE(ABORT, 'injected receipt failure'); END
                """);
        }

        await Assert.ThrowsAsync<IOException>(() => store.TrySettleAsync(pending, PostSettled(pending), staged, Commit, Cancel));
        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Equal(pending, await newJournal.ReadAsync(pending.Origin, Cancel));
        Assert.Equal(staged, await newDrafts.ReadAsync(staged.Scope, staged.DocumentKey, Cancel));
    }

    [Fact]
    public async Task DraftDatabaseInWalModeCannotAuthorizeAtomicReservation()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var baseline = PostDraft(pending);
        await drafts.SaveAsync(baseline, Cancel);
        using (var connection = OpenPostDrafts(directory.Path))
        {
            Execute(connection, "PRAGMA journal_mode = WAL");
        }

        await Assert.ThrowsAsync<IOException>(() => store.TryReserveAsync(pending, PostStage(pending), baseline, Cancel));
        Assert.Null(await journal.ReadAsync(pending.Origin, Cancel));
        using (var connection = OpenPostDrafts(directory.Path))
        {
            Execute(connection, "PRAGMA journal_mode = DELETE");
        }
        Assert.Equal(baseline, await drafts.ReadAsync(baseline.Scope, baseline.DocumentKey, Cancel));
    }

    [Fact]
    public async Task CanceledOrStalePostReservationDoesNotLeaveDraftCorrelation()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var baseline = PostDraft(pending);
        var concurrent = baseline with { RawContent = "newer draft" };
        await drafts.SaveAsync(concurrent, Cancel);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.TryReserveAsync(pending, PostStage(pending), concurrent, canceled.Token));
        Assert.False(await store.TryReserveAsync(pending, PostStage(pending), baseline, Cancel));
        Assert.Equal(concurrent, await drafts.ReadAsync(baseline.Scope, baseline.DocumentKey, Cancel));
        Assert.Null(await journal.ReadAsync(pending.Origin, Cancel));
    }

    [Fact]
    public async Task ExistingOriginSlotBlocksAtomicReservationWithoutChangingDraft()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var baseline = PostDraft(pending);
        var oldWriter = Operation(2);
        var otherOrigin = PostOperation() with { Origin = "https://other.example.test" };
        await drafts.SaveAsync(baseline, Cancel);
        Assert.True(await journal.TryReserveAsync(oldWriter, Cancel));
        Assert.True(await journal.TryReserveAsync(otherOrigin, Cancel));

        Assert.False(await store.TryReserveAsync(pending, PostStage(pending), baseline, Cancel));
        Assert.Equal(baseline, await drafts.ReadAsync(baseline.Scope, baseline.DocumentKey, Cancel));
        Assert.Equal(oldWriter, await journal.ReadAsync(pending.Origin, Cancel));
        Assert.Equal(otherOrigin, await journal.ReadAsync(otherOrigin.Origin, Cancel));
    }

    [Fact]
    public async Task SettlementDeclineAndCanceledCommitPreserveDraftAndSlot()
    {
        using var directory = new ScratchDirectory();
        var (journal, _, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var staged = PostStage(pending);
        var settled = PostSettled(pending);
        Assert.True(await store.TryReserveAsync(pending, staged, null, Cancel));

        Assert.False(await store.TrySettleAsync(pending, settled, staged, _ => false, Cancel));
        using var canceled = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.TrySettleAsync(pending, settled, staged, commit =>
            {
                canceled.Cancel();
                commit();
                return true;
            }, canceled.Token));

        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Equal(staged, await newDrafts.ReadAsync(staged.Scope, staged.DocumentKey, Cancel));
        Assert.Equal(pending, await newJournal.ReadAsync(pending.Origin, Cancel));
        Assert.False(await journal.TryReserveAsync(Operation(2), Cancel));
    }

    [Fact]
    public async Task SettlementRequiresExactReservationAndDraftWithoutTouchingEither()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var staged = PostStage(pending);
        Assert.True(await store.TryReserveAsync(pending, staged, null, Cancel));

        Assert.False(await store.TrySettleAsync(pending with { OperationId = Guid.NewGuid() },
            PostSettled(pending), staged, Commit, Cancel));
        Assert.False(await store.TrySettleAsync(pending, PostSettled(pending), PostDraft(pending), Commit, Cancel));
        Assert.Equal(staged, await drafts.ReadAsync(staged.Scope, staged.DocumentKey, Cancel));
        Assert.Equal(pending, await journal.ReadAsync(pending.Origin, Cancel));
    }

    [Fact]
    public async Task AtomicSalesPostRejectsDraftFromOtherActorOriginOrServerId()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, store) = PostStore(directory.Path);
        var pending = PostOperation();
        var staged = PostStage(pending);
        LocalDraft[] invalid =
        [
            staged with { Scope = staged.Scope with { ActorUserId = 2 } },
            staged with { Scope = staged.Scope with { Origin = "https://other.example.test" } },
            staged with { ServerId = "43" },
        ];
        foreach (var draft in invalid)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => store.TryReserveAsync(pending, draft, null, Cancel));
            Assert.Null(await drafts.ReadAsync(draft.Scope, draft.DocumentKey, Cancel));
        }
        Assert.Null(await journal.ReadAsync(pending.Origin, Cancel));
    }

    [Fact]
    public async Task ProcessKilledBeforePairedReserveCommitRestoresDraftAndLeavesOriginUnreserved()
    {
        using var directory = new ScratchDirectory();
        var (journal, drafts, _) = PostStore(directory.Path);
        var pending = TestProcessPost();
        var original = PostDraft(pending);
        await drafts.SaveAsync(original, Cancel);
        Assert.Null(await journal.ReadAsync(pending.Origin, Cancel));

        using var process = StartWorker(directory.Path, 1, "--sales-post-worker");
        using (var connection = OpenPostDrafts(directory.Path))
        using (var reader = connection.BeginTransaction(deferred: true))
        {
            // A real read keeps a SHARED lock. A rollback-mode writer can modify both
            // files in its transaction but cannot obtain the EXCLUSIVE lock to commit.
            using var read = connection.CreateCommand();
            read.Transaction = reader;
            read.CommandText = "SELECT COUNT(*) FROM local_drafts";
            Assert.Equal(1L, read.ExecuteScalar());
            try
            {
                Assert.Equal("ready", await WorkerLine(process));
                await process.StandardInput.WriteLineAsync("reserve:before-commit");
                string originRollback = Path.Combine(directory.Path, PostJournalDirectory, FileName + "-journal");
                string draftRollback = Path.Combine(directory.Path, PostDraftDirectory, DraftFileName + "-journal");
                var elapsed = Stopwatch.StartNew();
                while ((!File.Exists(originRollback) || !File.Exists(draftRollback)) &&
                    !process.HasExited && elapsed.Elapsed < TimeSpan.FromSeconds(3))
                    await Task.Delay(TimeSpan.FromMilliseconds(20), Cancel);

                Assert.True(File.Exists(originRollback), "The worker never tentatively reserved the origin.");
                Assert.True(File.Exists(draftRollback), "The worker never tentatively staged the draft.");
                Assert.False(process.HasExited);
            }
            finally
            {
                await KillWorker(process);
            }
        }

        var (newJournal, newDrafts, _) = PostStore(directory.Path);
        Assert.Equal(original, await newDrafts.ReadAsync(original.Scope, original.DocumentKey, Cancel));
        Assert.Null(await newJournal.ReadAsync(pending.Origin, Cancel));
        Assert.True(await newJournal.TryReserveAsync(Operation(2), Cancel));
    }

    [Theory]
    [InlineData("reserve", "reserved", true)]
    [InlineData("settle", "uncommitted", true)]
    [InlineData("settle", "committed", false)]
    public async Task ProcessKilledAtPostTransactionBoundaryReopensConsistentState(string command, string boundary,
        bool pendingAfterReopen)
    {
        using var directory = new ScratchDirectory();
        using var process = StartWorker(directory.Path, 1, "--sales-post-worker");
        try
        {
            Assert.Equal("ready", await WorkerLine(process));
            await process.StandardInput.WriteLineAsync(command + ":" + boundary);
            Assert.Equal(boundary, await WorkerLine(process));
            await KillWorker(process);

            var (journal, drafts, _) = PostStore(directory.Path);
            var expected = TestProcessPost();
            var draft = pendingAfterReopen ? PostStage(expected) : PostSettled(expected);
            Assert.Equal(draft, await drafts.ReadAsync(draft.Scope, draft.DocumentKey, Cancel));
            Assert.Equal(pendingAfterReopen ? expected : null, await journal.ReadAsync(expected.Origin, Cancel));
            Assert.Equal(!pendingAfterReopen, await journal.TryReserveAsync(Operation(2), Cancel));
        }
        finally
        {
            await KillWorker(process);
        }
    }

    internal static (SqlitePendingOperationStore Journal, SqliteLocalDraftStore Drafts, SqliteSalesPostDraftStore Combined)
        PostStore(string root)
    {
        var journal = new SqlitePendingOperationStore(Path.Combine(root, PostJournalDirectory));
        var drafts = new SqliteLocalDraftStore(Path.Combine(root, PostDraftDirectory));
        return (journal, drafts, new SqliteSalesPostDraftStore(journal, drafts));
    }

    internal static PendingOperation TestProcessPost() =>
        PostOperation() with { OperationId = Guid.Parse("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee") };

    internal static LocalDraft PostStage(PendingOperation pending) =>
        PostDraft(pending) with { RawContent = $"Pending {pending.OperationId:D}" };

    internal static LocalDraft PostSettled(PendingOperation pending) =>
        PostDraft(pending) with { RawContent = "Posted receipt", ServerVersion = "AgAAAAAAAAA=" };

    private static PendingOperation PostOperation() =>
        Operation() with { Kind = "Sales.Post", Method = "POST", RouteScope = "/api/v1/sales-receipts/{saleId}/post" };

    internal static LocalDraft PostDraft(PendingOperation pending) =>
        new(new DraftScope(pending.Origin, "Laptop", pending.ActorUserId), "sales/42", "Original draft", "42", "AQAAAAAAAAA=");

    private static SqliteConnection OpenPostDrafts(string directory)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, PostDraftDirectory, DraftFileName),
            Mode = SqliteOpenMode.ReadWrite, Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }
}
