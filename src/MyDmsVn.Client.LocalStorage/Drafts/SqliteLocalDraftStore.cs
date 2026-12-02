using System.Text;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.LocalStorage.Migrations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

public sealed class SqliteLocalDraftStore(string directory) : IConditionalLocalDraftStore, ILocalDraftIndex
{
    private const int MaxContentBytes = 4 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal SqliteDatabase Database { get; } = new(directory, "drafts.sqlite3", 0x4d594452, 1, Migrate);

    public Task<IReadOnlyList<string>> ListKeysAsync(DraftScope scope, string prefix, CancellationToken cancellationToken)
    {
        ValidateKey(scope, prefix);
        return Database.RunAsync<IReadOnlyList<string>>(connection =>
        {
            using var select = KeyCommand(connection, null, scope, prefix, """
                SELECT document_key FROM local_drafts
                WHERE origin = $origin AND profile = $profile AND actor_user_id = $actor
                    AND substr(document_key, 1, length($key)) = $key
                ORDER BY document_key
                """);
            using var rows = select.ExecuteReader();
            var keys = new List<string>();
            while (rows.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                keys.Add(rows.GetString(0));
            }
            return keys;
        }, cancellationToken);
    }

    public Task<LocalDraft?> ReadAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken)
    {
        ValidateKey(scope, documentKey);
        return Database.RunAsync(connection => Read(connection, null, scope, documentKey), cancellationToken);
    }

    private static LocalDraft? Read(SqliteConnection connection, SqliteTransaction? transaction, DraftScope scope, string documentKey, string table = "main.local_drafts")
    {
        using var select = KeyCommand(connection, transaction, scope, documentKey, $"""
            SELECT raw_content, server_id, server_version FROM {table}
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
    }

    public Task SaveAsync(LocalDraft draft, CancellationToken cancellationToken) =>
        SaveCoreAsync(draft, null, conditional: false, cancellationToken);

    public Task<bool> TrySaveAsync(LocalDraft draft, LocalDraft? expected, CancellationToken cancellationToken) =>
        SaveCoreAsync(draft, expected, conditional: true, cancellationToken);

    private Task<bool> SaveCoreAsync(LocalDraft draft, LocalDraft? expected, bool conditional, CancellationToken cancellationToken)
    {
        byte[] rawContent = EncodeForSave(draft, expected);
        return Database.RunAsync(connection =>
        {
            using var transaction = connection.BeginTransaction(deferred: false);
            if (conditional && Read(connection, transaction, draft.Scope, draft.DocumentKey) != expected)
                return false;
            bool saved = Save(connection, transaction, draft, rawContent);
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return saved;
        }, cancellationToken);
    }

    internal static byte[] EncodeForSave(LocalDraft draft, LocalDraft? expected)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ValidateKey(draft.Scope, draft.DocumentKey);
        ArgumentNullException.ThrowIfNull(draft.RawContent);
        if (expected is not null && (expected.Scope != draft.Scope || expected.DocumentKey != draft.DocumentKey))
            throw new ArgumentException("The expected draft must belong to the same key.", nameof(expected));
        if (Utf8.GetByteCount(draft.RawContent) > MaxContentBytes ||
            !IsBaselineToken(draft.ServerId) || !IsBaselineToken(draft.ServerVersion))
            throw new ArgumentException("The local draft exceeds its storage limits or has an invalid baseline.", nameof(draft));
        return Utf8.GetBytes(draft.RawContent);
    }

    internal static bool SaveAttached(SqliteConnection connection, SqliteTransaction transaction, LocalDraft draft,
        LocalDraft? expected, byte[] rawContent)
    {
        const string table = "drafts.local_drafts";
        return Read(connection, transaction, draft.Scope, draft.DocumentKey, table) == expected &&
            Save(connection, transaction, draft, rawContent, table);
    }

    private static bool Save(SqliteConnection connection, SqliteTransaction transaction, LocalDraft draft,
        byte[] rawContent, string table = "main.local_drafts")
    {
        using var save = KeyCommand(connection, transaction, draft.Scope, draft.DocumentKey, $"""
            INSERT INTO {table} (origin, profile, actor_user_id, document_key, raw_content, server_id, server_version)
            VALUES ($origin, $profile, $actor, $key, $raw, $server, $version)
            ON CONFLICT (origin, profile, actor_user_id, document_key)
            DO UPDATE SET raw_content = excluded.raw_content, server_id = excluded.server_id, server_version = excluded.server_version
            """);
        save.Parameters.Add("$raw", SqliteType.Blob).Value = rawContent;
        save.Parameters.AddWithValue("$server", (object?)draft.ServerId ?? DBNull.Value);
        save.Parameters.AddWithValue("$version", (object?)draft.ServerVersion ?? DBNull.Value);
        return save.ExecuteNonQuery() == 1;
    }

    public Task DeleteAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken)
    {
        ValidateKey(scope, documentKey);
        return Database.RunAsync(connection =>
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
