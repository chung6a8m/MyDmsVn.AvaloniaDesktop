using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    private const string Origin = "https://example.test";
    private const string FileName = "pending-operations.sqlite3";
    private CancellationToken Cancel => TestContext.Current.CancellationToken;

    internal static PendingOperation Operation(int actor = 1) =>
        new(Origin, "web5-resolution-v1", Guid.Parse("804fd101-8a2c-4c71-b676-550f4afdd970"), actor,
            Guid.NewGuid(), new string('a', 64), "Sales.Update", "PUT", "/api/v1/sales-receipts/{saleId}/draft", 42);

    private static bool Commit(Action action)
    {
        action();
        return true;
    }

    [Fact]
    public async Task DeclinedSettlementRollsBackTheExactDeleteBeforeReopening()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var expected = Operation();
        Assert.True(await store.TryReserveAsync(expected, Cancel));

        bool guardEntered = false;
        Assert.False(await store.TrySettleAsync(expected, _ =>
        {
            guardEntered = true;
            return false;
        }, Cancel));
        Assert.True(guardEntered);

        var reopened = new SqlitePendingOperationStore(directory.Path);
        Assert.Equal(expected, await reopened.ReadAsync(Origin, Cancel));
        Assert.False(await reopened.TryReserveAsync(Operation(2), Cancel));
        Assert.True(await reopened.TrySettleAsync(expected, Commit, Cancel));
    }

    [Fact]
    public async Task OnlyExpectedIdentityCanSettleSlotAcrossStoreInstances()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var expected = Operation();
        Assert.True(await store.TryReserveAsync(expected, Cancel));

        var reopened = new SqlitePendingOperationStore(directory.Path);
        Assert.Equal(expected, await reopened.ReadAsync(Origin, Cancel));
        Assert.False(await reopened.TryReserveAsync(Operation(2), Cancel));
        Assert.False(await reopened.TrySettleAsync(expected with { ActorUserId = 2 }, Commit, Cancel));
        Assert.Equal(expected, await reopened.ReadAsync(Origin, Cancel));
        Assert.True(await reopened.TrySettleAsync(expected, Commit, Cancel));
        Assert.Null(await store.ReadAsync(Origin, Cancel));

        var next = Operation(2);
        Assert.True(await reopened.TryReserveAsync(next, Cancel));
        Assert.False(await reopened.TrySettleAsync(expected, Commit, Cancel));
        Assert.Equal(next, await reopened.ReadAsync(Origin, Cancel));
    }

    [Fact]
    public async Task ExistingSchemaTwoJournalKeepsItsFenceAndNewMembershipStoresExactRole()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var membership = Operation() with
        {
            Protocol = "master-write-v1", Kind = "Security.User.SetMembership", Method = "POST",
            RouteScope = "/api/v1/security/mutations", RelatedSecurityRoleId = 3
        };
        Assert.True(await store.TryReserveAsync(membership, Cancel));
        using (var previousSchema = OpenJournal(directory.Path))
            Execute(previousSchema, "ALTER TABLE pending_operations DROP COLUMN related_security_role_id;");

        var reopened = new SqlitePendingOperationStore(directory.Path);
        var legacy = membership with { RelatedSecurityRoleId = null };
        Assert.Equal(legacy, await reopened.ReadAsync(Origin, Cancel));
        Assert.False(await reopened.TryReserveAsync(membership, Cancel));
        Assert.False(await reopened.TrySettleAsync(membership, Commit, Cancel));
        Assert.True(await reopened.TrySettleAsync(legacy, Commit, Cancel));

        var next = membership with { OperationId = Guid.NewGuid() };
        Assert.True(await reopened.TryReserveAsync(next, Cancel));
        Assert.Equal(next, await store.ReadAsync(Origin, Cancel));
        using (var previousReader = OpenJournal(directory.Path))
        {
            using var query = previousReader.CreateCommand();
            query.CommandText = "PRAGMA user_version";
            Assert.Equal(2L, query.ExecuteScalar());
            query.CommandText = "SELECT operation_id FROM pending_operations";
            Assert.Equal(next.OperationId.ToString("D"), query.ExecuteScalar());
        }
        Assert.False(await store.TrySettleAsync(next with { RelatedSecurityRoleId = 4 }, Commit, Cancel));
        Assert.True(await store.TrySettleAsync(next, Commit, Cancel));
    }

    [Fact]
    public async Task OtherOriginsHaveIndependentSlots()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        var one = Operation();
        var two = one with { Origin = "https://other.example.test", OperationId = Guid.NewGuid() };
        Assert.True(await store.TryReserveAsync(one, Cancel));
        Assert.True(await store.TryReserveAsync(two, Cancel));
        Assert.Equal(one, await store.ReadAsync(Origin, Cancel));
        Assert.Equal(two, await store.ReadAsync(two.Origin, Cancel));
    }

    [Theory]
    [InlineData("")]
    [InlineData("unexpected content")]
    public async Task CorruptFileSurvivesFailedReadAndReserve(string contents)
    {
        using var directory = new ScratchDirectory();
        var journal = Path.Combine(directory.Path, FileName);
        await File.WriteAllTextAsync(journal, contents, Cancel);
        var store = new SqlitePendingOperationStore(directory.Path);
        await Assert.ThrowsAsync<IOException>(() => store.ReadAsync(Origin, Cancel));
        await Assert.ThrowsAsync<IOException>(() => store.TryReserveAsync(Operation(), Cancel));
        Assert.Equal(contents, await File.ReadAllTextAsync(journal, Cancel));
    }

    [Fact]
    public async Task FutureSchemaCannotBeDowngradedOrReplaced()
    {
        using var directory = new ScratchDirectory();
        var store = new SqlitePendingOperationStore(directory.Path);
        Assert.True(await store.TryReserveAsync(Operation(), Cancel));
        using (var connection = OpenJournal(directory.Path))
        {
            Execute(connection, "PRAGMA user_version = 999");
        }

        var path = Path.Combine(directory.Path, FileName);
        var original = await File.ReadAllBytesAsync(path, Cancel);
        await Assert.ThrowsAsync<IOException>(() => store.TryReserveAsync(Operation(2), Cancel));
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Cancel));
    }

    [Fact]
    public async Task NonDirectoryCannotAuthorizeReservation()
    {
        using var directory = new ScratchDirectory();
        var blocked = Path.Combine(directory.Path, "file");
        await File.WriteAllTextAsync(blocked, "blocked", Cancel);
        var store = new SqlitePendingOperationStore(blocked);
        await Assert.ThrowsAsync<IOException>(() => store.TryReserveAsync(Operation(), Cancel));
        Assert.Equal("blocked", await File.ReadAllTextAsync(blocked, Cancel));
    }

    internal static SqliteConnection OpenJournal(string directory)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, FileName),
            Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
