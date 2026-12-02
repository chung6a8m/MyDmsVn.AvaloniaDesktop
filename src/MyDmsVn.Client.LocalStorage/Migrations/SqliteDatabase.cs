using Microsoft.Data.Sqlite;

namespace MyDmsVn.Client.LocalStorage.Migrations;

internal sealed class SqliteDatabase(string directory, string fileName, int applicationId,
    int currentVersion, Action<SqliteConnection, SqliteTransaction, int> migrate)
{
    private readonly string _path = Path.Combine(Path.GetFullPath(directory), fileName);

    // The SQLite provider does synchronous I/O. Keep it off the UI thread, and check cancellation
    // before committing rather than reporting a cancelled write after its durable commit.
    public Task<T> RunAsync<T>(Func<SqliteConnection, T> operation, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            try
            {
                using var connection = Open(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return operation(connection);
            }
            catch (Exception exception) when (exception is SqliteException or UnauthorizedAccessException)
            {
                throw new IOException("The local database could not be accessed.", exception);
            }
        }, cancellationToken);

    public static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    public static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = Command(connection, transaction, sql);
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open(CancellationToken cancellationToken)
    {
        if (!Exists(_path))
            Initialize(cancellationToken);

        var connection = Connect(_path);
        try
        {
            if (IntegerPragma(connection, null, "application_id") != applicationId)
                throw new IOException("The local database has an unrecognized format.");

            if (IntegerPragma(connection, null, "user_version") != currentVersion)
            {
                using var transaction = connection.BeginTransaction(deferred: false);
                // Another process may have migrated while this connection acquired the lock.
                int version = IntegerPragma(connection, transaction, "user_version");
                if (version != currentVersion)
                {
                    if (version <= 0 || version > currentVersion)
                        throw new IOException("The local database has an unsupported schema version.");
                    migrate(connection, transaction, version);
                }
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
            }
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void Initialize(CancellationToken cancellationToken)
    {
        // A missing database with a remaining sidecar is not an empty store.
        if ((Exists(_path + "-journal") || Exists(_path + "-wal") || Exists(_path + "-shm")) && !Exists(_path))
            throw new IOException("The local database is missing while its journal still exists.");

        var directoryPath = Path.GetDirectoryName(_path)!;
        var ownerMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(directoryPath);
        else
            Directory.CreateDirectory(directoryPath, ownerMode | UnixFileMode.UserExecute);

        // Publish only a complete SQLite file. An interrupted initialization must not look like
        // a corrupt existing database, and concurrent launch must never overwrite the winner.
        string temporary = Path.Combine(directoryPath, $".{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = ownerMode;
            using (new FileStream(temporary, options))
                created = true;
            using (var connection = Connect(temporary))
            {
                using var transaction = connection.BeginTransaction(deferred: false);
                Execute(connection, transaction, FormattableString.Invariant($"PRAGMA application_id = {applicationId}"));
                migrate(connection, transaction, 0);
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
            }
            try
            {
                File.Move(temporary, _path, overwrite: false);
            }
            catch (IOException) when (Exists(_path))
            {
                // Use the winner only after opening and validating it in the normal path.
            }
        }
        finally
        {
            if (created)
                File.Delete(temporary);
        }
    }

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = 5
        }.ToString());
        try
        {
            connection.Open();
            using var journalMode = Command(connection, null, "PRAGMA journal_mode");
            if (journalMode.ExecuteScalar() is not string mode || mode != "delete")
                throw new IOException("The local database has an unexpected journal mode.");
            // EXTRA also synchronizes the rollback journal directory after commit on Unix.
            Execute(connection, null, "PRAGMA synchronous = EXTRA");
            if (OperatingSystem.IsMacOS())
                Execute(connection, null, "PRAGMA fullfsync = ON");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static int IntegerPragma(SqliteConnection connection, SqliteTransaction? transaction, string name)
    {
        using var command = Command(connection, transaction, $"PRAGMA {name}");
        return checked((int)(long)command.ExecuteScalar()!);
    }

    private static bool Exists(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("The local database path must name a regular file.");
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
}
