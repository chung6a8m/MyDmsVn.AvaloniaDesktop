using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    [Theory]
    [InlineData("web4-v1")]
    [InlineData("readback")]
    [InlineData("future-protocol-v9")]
    [InlineData("master-write-v1")]
    public async Task VersionOneMigrationPreservesOriginalIdentityAndOriginFence(string protocol)
    {
        using var directory = new ScratchDirectory();
        var pending = Operation() with { Protocol = protocol };
        if (protocol == "master-write-v1")
            pending = pending with { Kind = "Catalog.products.Update", RouteScope = "/api/v1/catalog/products/{id}" };
        SeedVersionOneJournal(directory.Path, pending);

        var migrated = new SqlitePendingOperationStore(directory.Path);
        Assert.Equal(pending, await migrated.ReadAsync(Origin, Cancel));
        Assert.False(await migrated.TryReserveAsync(Operation(2), Cancel));
        using var verified = OpenJournal(directory.Path);
        using var query = verified.CreateCommand();
        query.CommandText = "PRAGMA user_version";
        Assert.Equal(2L, query.ExecuteScalar());

        if (protocol == "web4-v1")
        {
            Assert.False(await migrated.TrySettleAsync(pending with { Fingerprint = new string('b', 64) }, Commit, Cancel));
            Assert.True(await migrated.TrySettleAsync(pending, Commit, Cancel));
            Assert.Null(await migrated.ReadAsync(Origin, Cancel));
        }
    }

    private static void SeedVersionOneJournal(string directory, PendingOperation pending)
    {
        using var connection = OpenJournal(directory);
        Execute(connection, """
            PRAGMA application_id = 1297698894;
            PRAGMA user_version = 1;
            CREATE TABLE pending_operations (
                origin TEXT PRIMARY KEY,
                protocol TEXT NOT NULL,
                deployment_epoch TEXT NOT NULL,
                actor_user_id INTEGER NOT NULL,
                operation_id TEXT NOT NULL,
                fingerprint TEXT NOT NULL,
                kind TEXT NOT NULL,
                method TEXT NOT NULL,
                route_scope TEXT NOT NULL,
                target_id INTEGER
            );
            """);
        InsertLegacyPending(connection, pending);
    }

    private static void InsertLegacyPending(SqliteConnection connection, PendingOperation pending)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO pending_operations VALUES
                ($origin, $protocol, $epoch, $actor, $id, $fingerprint, $kind, $method, $route, $target)
            """;
        command.Parameters.AddWithValue("$origin", pending.Origin);
        command.Parameters.AddWithValue("$protocol", pending.Protocol);
        command.Parameters.AddWithValue("$epoch", pending.DeploymentEpoch.ToString("D"));
        command.Parameters.AddWithValue("$actor", pending.ActorUserId);
        command.Parameters.AddWithValue("$id", pending.OperationId.ToString("D"));
        command.Parameters.AddWithValue("$fingerprint", pending.Fingerprint);
        command.Parameters.AddWithValue("$kind", pending.Kind);
        command.Parameters.AddWithValue("$method", pending.Method);
        command.Parameters.AddWithValue("$route", pending.RouteScope);
        command.Parameters.AddWithValue("$target", (object?)pending.TargetId ?? DBNull.Value);
        command.ExecuteNonQuery();
    }
}
