using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    [Fact]
    public async Task SqliteFullCannotReserveAnOriginAndDoesNotClearExistingSlots()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var retained = Operation();
        Assert.True(await store.TryReserveAsync(retained, Cancel));
        var limited = new SqlitePendingOperationStore(directory.Path, maximumPageCount: 2);
        PendingOperation? rejected = null;
        for (var i = 0; i < 100; i++)
        {
            var candidate = Operation() with { Origin = $"https://test-{i}.example.test" };
            try
            {
                Assert.True(await limited.TryReserveAsync(candidate, Cancel));
            }
            catch (IOException error)
            {
                var sqlite = Assert.IsType<SqliteException>(error.InnerException);
                Assert.Equal(13, sqlite.SqliteErrorCode); // SQLITE_FULL
                rejected = candidate;
                break;
            }
        }

        Assert.NotNull(rejected);
        Assert.Null(await store.ReadAsync(rejected.Origin, Cancel));
        Assert.Equal(retained, await store.ReadAsync(Origin, Cancel));
        Assert.False(await store.TryReserveAsync(Operation(2), Cancel));
    }

    [Fact]
    public async Task ProcessKilledInUncommittedSettlementLeavesPriorReservation()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var pending = Operation();
        Assert.True(await store.TryReserveAsync(pending, Cancel));

        using var process = StartWorker(directory.Path, 1);
        try
        {
            Assert.Equal("ready", await WorkerLine(process));
            await process.StandardInput.WriteLineAsync("interrupt-settlement");
            Assert.Equal("uncommitted", await WorkerLine(process));
            await KillWorker(process);

            var reopened = new SqlitePendingOperationStore(directory.Path);
            Assert.Equal(pending, await reopened.ReadAsync(Origin, Cancel));
            Assert.False(await reopened.TryReserveAsync(Operation(2), Cancel));
            Assert.True(await reopened.TrySettleAsync(pending, Commit, Cancel));
        }
        finally
        {
            await KillWorker(process);
        }
    }
}
