using System.Text;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.LocalStorage.Migrations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

public sealed class SqliteLocalDraftStore(string directory) : ILocalDraftStore
{
    private const int MaxContentBytes = 4 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private readonly SqliteDatabase _database = new(directory, "drafts.sqlite3", 0x4d594452, 1, Migrate);

    public Task<LocalDraft?> ReadAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken)
    {
        ValidateKey(scope, documentKey);
        return _database.RunAsync<LocalDraft?>(connection =>
        {
            using var select = KeyCommand(connection, null, scope, documentKey, """
                SELECT raw_content, server_id, server_version FROM local_drafts
                WHERE origin = $origin AND profile = $profile AND actor_user_id = $actor AND document_key = $key
                """);
            using var row = select.ExecuteReader();
            if (!row.Read())
                return null;

            try
            {
                var raw = (byte[])row.GetValue(0);
                if (raw.Length > MaxContentBytes)
                    throw new IOException("The local draft exceeds its storage limit.");
                return new LocalDraft(scope, documentKey, Utf8.GetString(raw),
                    row.IsDBNull(1) ? null : row.GetString(1), row.IsDBNull(2) ? null : row.GetString(2));
            }
            catch (Exception exception) when (exception is InvalidCastException or DecoderFallbackException)
            {
                throw new IOException("The local draft cannot be decoded.", exception);
            }
        }, cancellationToken);
    }

    public Task SaveAsync(LocalDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ValidateKey(draft.Scope, draft.DocumentKey);
        ArgumentNullException.ThrowIfNull(draft.RawContent);
        if (Utf8.GetByteCount(draft.RawContent) > MaxContentBytes ||
            !IsBaselineToken(draft.ServerId) || !IsBaselineToken(draft.ServerVersion))
            throw new ArgumentException("The local draft exceeds its storage limits or has an invalid baseline.", nameof(draft));
        byte[] rawContent = Utf8.GetBytes(draft.RawContent);

        return _database.RunAsync(connection =>
        {
            using var transaction = connection.BeginTransaction(deferred: false);
            using var save = KeyCommand(connection, transaction, draft.Scope, draft.DocumentKey, """
                INSERT INTO local_drafts (origin, profile, actor_user_id, document_key, raw_content, server_id, server_version)
                VALUES ($origin, $profile, $actor, $key, $raw, $server, $version)
                ON CONFLICT (origin, profile, actor_user_id, document_key)
                DO UPDATE SET raw_content = excluded.raw_content, server_id = excluded.server_id, server_version = excluded.server_version
                """);
            save.Parameters.Add("$raw", SqliteType.Blob).Value = rawContent;
            save.Parameters.AddWithValue("$server", (object?)draft.ServerId ?? DBNull.Value);
            save.Parameters.AddWithValue("$version", (object?)draft.ServerVersion ?? DBNull.Value);
            int count = save.ExecuteNonQuery();
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return count;
        }, cancellationToken);
    }

    public Task DeleteAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken)
    {
        ValidateKey(scope, documentKey);
        return _database.RunAsync(connection =>
        {
            using var transaction = connection.BeginTransaction(deferred: false);
            using var delete = KeyCommand(connection, transaction, scope, documentKey, """
                DELETE FROM local_drafts
                WHERE origin = $origin AND profile = $profile AND actor_user_id = $actor AND document_key = $key
                """);
            int count = delete.ExecuteNonQuery();
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return count;
        }, cancellationToken);
    }

    private static SqliteCommand KeyCommand(SqliteConnection connection, SqliteTransaction? transaction,
        DraftScope scope, string key, string sql)
    {
        var command = SqliteDatabase.Command(connection, transaction, sql);
        command.Parameters.AddWithValue("$origin", scope.Origin);
        command.Parameters.AddWithValue("$profile", scope.Profile);
        command.Parameters.AddWithValue("$actor", scope.ActorUserId);
        command.Parameters.AddWithValue("$key", key);
        return command;
    }

    private static void ValidateKey(DraftScope scope, string key)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Validate();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 160 || key.Any(char.IsControl))
            throw new ArgumentException("Invalid local draft key.", nameof(key));
    }

    private static bool IsBaselineToken(string? value) =>
        value is null || (value.Length is > 0 and <= 128 && !value.Any(char.IsControl));

    private static void Migrate(SqliteConnection connection, SqliteTransaction transaction, int fromVersion)
    {
        // Version 1 is the first draft format. A version other than zero is rejected before this step.
        SqliteDatabase.Execute(connection, transaction, """
            CREATE TABLE local_drafts (
                origin TEXT NOT NULL CHECK(length(origin) BETWEEN 1 AND 300),
                profile TEXT NOT NULL CHECK(length(profile) BETWEEN 1 AND 128),
                actor_user_id INTEGER NOT NULL CHECK(actor_user_id BETWEEN 1 AND 2147483647),
                document_key TEXT NOT NULL CHECK(length(document_key) BETWEEN 1 AND 160),
                raw_content BLOB NOT NULL CHECK(length(raw_content) <= 4194304),
                server_id TEXT CHECK(length(server_id) BETWEEN 1 AND 128),
                server_version TEXT CHECK(length(server_version) BETWEEN 1 AND 128),
                PRIMARY KEY (origin, profile, actor_user_id, document_key)
            ) STRICT, WITHOUT ROWID;
            PRAGMA user_version = 1;
            """);
    }
}
