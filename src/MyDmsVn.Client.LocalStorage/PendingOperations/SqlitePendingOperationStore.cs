using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage.Migrations;

namespace MyDmsVn.Client.LocalStorage.PendingOperations;

public sealed class SqlitePendingOperationStore : IPendingOperationStore
{
    internal SqliteDatabase Database { get; }
    private readonly int? _maximumPageCount;

    public SqlitePendingOperationStore(string directory) : this(directory, null) { }

    // Inject a real quota failure without exhausting the test machine's disk.
    internal SqlitePendingOperationStore(string directory, int? maximumPageCount)
    {
        Database = new(directory, "pending-operations.sqlite3", 0x4d59504e, 2, Migrate);
        _maximumPageCount = maximumPageCount;
    }

    public Task<PendingOperation?> ReadAsync(string origin, CancellationToken cancellationToken)
    {
        ValidateOrigin(origin);
        return Database.RunAsync(connection => Read(connection, null, origin), cancellationToken);
    }

    public Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pending);
        pending.Validate();
        return Database.RunAsync(connection =>
        {
            if (_maximumPageCount is { } maximum)
                SqliteDatabase.Execute(connection, null, FormattableString.Invariant($"PRAGMA max_page_count = {maximum}"));
            // BEGIN IMMEDIATE acquires SQLite's cross-process writer lock before the insert.
            // The primary key is the entire fence scope, independent of actor and profile.
            using var transaction = connection.BeginTransaction(deferred: false);
            bool reserved = TryInsert(connection, transaction, pending);
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return reserved;
        }, cancellationToken);
    }

    public Task<bool> TrySettleAsync(PendingOperation expected, Func<Action, bool> commitIfAuthorized,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(commitIfAuthorized);
        expected.ValidateForRecovery();
        return Database.RunAsync(connection =>
        {
            using var transaction = connection.BeginTransaction(deferred: false);
            if (!TryDeleteExact(connection, transaction, expected))
                return false;

            // SQLite lock acquisition and the exact DELETE precede the session guard.
            // Leaving this transaction without a commit rolls back the tentative delete.
            return commitIfAuthorized(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
            });
        }, cancellationToken);
    }

    internal static bool TryInsert(SqliteConnection connection, SqliteTransaction transaction, PendingOperation pending)
    {
        ValidateIntegrity(connection, transaction);
        using var insert = SqliteDatabase.Command(connection, transaction, """
            INSERT INTO main.pending_operations
                (origin, protocol, deployment_epoch, actor_user_id, operation_id, fingerprint, kind, method, route_scope, target_id)
            VALUES ($origin, $protocol, $epoch, $actor, $operation, $fingerprint, $kind, $method, $route, $target)
            ON CONFLICT (origin) DO NOTHING
            """);
        insert.Parameters.AddWithValue("$origin", pending.Origin);
        insert.Parameters.AddWithValue("$protocol", pending.Protocol);
        insert.Parameters.AddWithValue("$epoch", pending.DeploymentEpoch.ToString("D"));
        insert.Parameters.AddWithValue("$actor", pending.ActorUserId);
        insert.Parameters.AddWithValue("$operation", pending.OperationId.ToString("D"));
        insert.Parameters.AddWithValue("$fingerprint", pending.Fingerprint);
        insert.Parameters.AddWithValue("$kind", pending.Kind);
        insert.Parameters.AddWithValue("$method", pending.Method);
        insert.Parameters.AddWithValue("$route", pending.RouteScope);
        insert.Parameters.AddWithValue("$target", (object?)pending.TargetId ?? DBNull.Value);
        if (insert.ExecuteNonQuery() != 1)
            return false;
        if (pending.RelatedSecurityRoleId is { } roleId)
        {
            // Keep the v2 row readable by previous clients. Add the nullable metadata
            // only with the first successful membership reservation, in the same transaction.
            if (!HasRelatedRoleColumn(connection, transaction))
                SqliteDatabase.Execute(connection, transaction, """
                    ALTER TABLE pending_operations ADD COLUMN related_security_role_id INTEGER
                    CHECK(related_security_role_id IS NULL OR (protocol = 'master-write-v1'
                        AND kind = 'Security.User.SetMembership' AND related_security_role_id BETWEEN 1 AND 2147483647))
                    """);
            using var update = SqliteDatabase.Command(connection, transaction, """
                UPDATE main.pending_operations SET related_security_role_id = $role WHERE origin = $origin
                """);
            update.Parameters.AddWithValue("$role", roleId);
            update.Parameters.AddWithValue("$origin", pending.Origin);
            if (update.ExecuteNonQuery() != 1)
                throw new IOException("Could not preserve the required membership role metadata.");
        }
        return true;
    }

    internal static bool TryDeleteExact(SqliteConnection connection, SqliteTransaction transaction, PendingOperation expected)
    {
        ValidateIntegrity(connection, transaction);
        if (Read(connection, transaction, expected.Origin) != expected)
            return false;

        using var delete = SqliteDatabase.Command(connection, transaction, """
            DELETE FROM main.pending_operations WHERE origin = $origin
            """);
        delete.Parameters.AddWithValue("$origin", expected.Origin);
        if (delete.ExecuteNonQuery() != 1)
            throw new IOException("The pending journal changed during settlement.");
        return true;
    }

    private static PendingOperation? Read(SqliteConnection connection, SqliteTransaction? transaction, string origin)
    {
        string relatedRole = HasRelatedRoleColumn(connection, transaction) ? "related_security_role_id" : "NULL";
        using var select = SqliteDatabase.Command(connection, transaction, $"""
            SELECT protocol, deployment_epoch, actor_user_id, operation_id, fingerprint, kind, method, route_scope, target_id, {relatedRole}
            FROM main.pending_operations WHERE origin = $origin
            """);
        select.Parameters.AddWithValue("$origin", origin);
        using var row = select.ExecuteReader();
        if (!row.Read())
            return null;

        try
        {
            var pending = new PendingOperation(origin, row.GetString(0), ReadGuid(1), checked((int)row.GetInt64(2)),
                ReadGuid(3), row.GetString(4), row.GetString(5), row.GetString(6), row.GetString(7),
                row.IsDBNull(8) ? null : row.GetInt64(8))
            {
                RelatedSecurityRoleId = row.IsDBNull(9) ? null : checked((int)row.GetInt64(9))
            };
            pending.ValidateMetadata();
            if (row.Read())
                throw new IOException("The pending journal contains more than one record for the same origin.");
            return pending;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException or InvalidCastException)
        {
            throw new IOException("The pending journal contains invalid operation metadata.", exception);
        }

        Guid ReadGuid(int ordinal)
        {
            string text = row.GetString(ordinal);
            Guid value = Guid.ParseExact(text, "D");
            if (value.ToString("D") != text)
                throw new FormatException("The pending journal contains a non-canonical identifier.");
            return value;
        }
    }

    private static bool HasRelatedRoleColumn(SqliteConnection connection, SqliteTransaction? transaction)
    {
        using var query = SqliteDatabase.Command(connection, transaction, """
            SELECT 1 FROM pragma_table_info('pending_operations', 'main') WHERE name = 'related_security_role_id'
            """);
        return query.ExecuteScalar() is not null;
    }

    private static void ValidateOrigin(string origin)
    {
        var canonical = ConnectionProfile.Create("pending", origin).Origin;
        if (origin.Length > 300 || PendingOperation.CanonicalOrigin(canonical) != origin)
            throw new ArgumentException("Expected a canonical HTTPS origin.", nameof(origin));
    }

    private static void ValidateIntegrity(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var check = SqliteDatabase.Command(connection, transaction, "PRAGMA main.integrity_check(1)");
        if (!Equals(check.ExecuteScalar(), "ok"))
            throw new IOException("The pending journal failed its integrity check.");
    }

    private static void Migrate(SqliteConnection connection, SqliteTransaction transaction, int fromVersion)
    {
        if (fromVersion == 1)
            SqliteDatabase.Execute(connection, transaction, "ALTER TABLE pending_operations RENAME TO pending_operations_v1");

        SqliteDatabase.Execute(connection, transaction, """
            CREATE TABLE pending_operations (
                origin TEXT PRIMARY KEY CHECK(length(origin) BETWEEN 1 AND 300),
                protocol TEXT NOT NULL CHECK(length(protocol) BETWEEN 1 AND 48),
                deployment_epoch TEXT NOT NULL CHECK(length(deployment_epoch) = 36),
                actor_user_id INTEGER NOT NULL CHECK(actor_user_id BETWEEN 1 AND 2147483647),
                operation_id TEXT NOT NULL CHECK(length(operation_id) = 36),
                fingerprint TEXT NOT NULL CHECK(length(fingerprint) = 64),
                kind TEXT NOT NULL CHECK(length(kind) BETWEEN 1 AND 64),
                method TEXT NOT NULL CHECK(method IN ('POST', 'PUT', 'PATCH', 'DELETE')),
                route_scope TEXT NOT NULL CHECK(length(route_scope) BETWEEN 1 AND 160),
                target_id INTEGER CHECK(target_id > 0)
            ) STRICT, WITHOUT ROWID
            """);

        if (fromVersion == 1)
        {
            SqliteDatabase.Execute(connection, transaction, """
                INSERT INTO pending_operations
                    (origin, protocol, deployment_epoch, actor_user_id, operation_id, fingerprint, kind, method, route_scope, target_id)
                SELECT origin, protocol, deployment_epoch, actor_user_id, operation_id, fingerprint, kind, method, route_scope, target_id
                FROM pending_operations_v1;
                DROP TABLE pending_operations_v1;
                """);
        }

        ValidateIntegrity(connection, transaction);
        SqliteDatabase.Execute(connection, transaction, "PRAGMA user_version = 2");
    }
}
