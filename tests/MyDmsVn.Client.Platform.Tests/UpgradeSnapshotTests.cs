using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    private static readonly PendingOperation LegacyWrite = new(Origin, "web4-v1",
        Guid.Parse("804fd101-8a2c-4c71-b676-550f4afdd970"), 11,
        Guid.Parse("59e7b7e0-e0ee-443c-8b28-24370201f408"), new string('a', 64),
        "Sales.Update", "PUT", "/api/v1/sales-receipts/{saleId}/draft", 42);

    private static readonly LocalDraft LegacyDraft = new(new DraftScope(Origin, "Laptop", 11),
        "sample-sales", "  Phiếu bán chưa xong…\r\nSố lượng: -1,\t", "42", "AQAAAAAAAAA=");

    [Fact]
    public async Task UpgradeCopyRestoresLegacyStateAndRetainsFenceUntilExactSettlement()
    {
        using var original = new ScratchDirectory();
        using var upgrade = new ScratchDirectory();
        var source = CreateUpgradeSnapshot(original.Path);
        var target = SnapshotPaths(upgrade.Path);
        var sourceHashes = SnapshotFiles(source).Select(Sha256).ToArray();
        CopySnapshot(source, target);

        await AssertDraftAndLayoutPreserved(target);
        var migrated = new SqlitePendingOperationStore(target.PendingOperationsDirectory);
        Assert.Equal(LegacyWrite, await migrated.ReadAsync(Origin, Cancel));
        Assert.Equal(2L, JournalVersion(target));

        var masterWrite = Operation(12) with
        {
            Protocol = "master-write-v1",
            Kind = "Catalog.products.Update",
            RouteScope = "/api/v1/catalog/products/{id}"
        };
        Assert.False(await migrated.TryReserveAsync(masterWrite, Cancel));
        Assert.False(await migrated.TrySettleAsync(LegacyWrite with { ActorUserId = 12 }, Commit, Cancel));
        Assert.False(await migrated.TrySettleAsync(LegacyWrite with { Protocol = "web5-resolution-v1" }, Commit, Cancel));
        Assert.False(await migrated.TrySettleAsync(LegacyWrite with { Fingerprint = new string('b', 64) }, Commit, Cancel));
        Assert.Equal(LegacyWrite, await migrated.ReadAsync(Origin, Cancel));
        Assert.True(await migrated.TrySettleAsync(LegacyWrite, Commit, Cancel));
        Assert.True(await migrated.TryReserveAsync(masterWrite, Cancel));
        Assert.Equal(masterWrite, await migrated.ReadAsync(Origin, Cancel));

        await AssertDraftAndLayoutPreserved(target);
        Assert.Equal(sourceHashes, SnapshotFiles(source).Select(Sha256));
        Assert.Equal(1L, JournalVersion(source));
    }

    [Fact]
    public async Task FailedUpgradeCannotReplaceJournalOrAuthorizeNewWrite()
    {
        using var original = new ScratchDirectory();
        using var upgrade = new ScratchDirectory();
        var source = CreateUpgradeSnapshot(original.Path);
        var target = SnapshotPaths(upgrade.Path);
        var sourceHashes = SnapshotFiles(source).Select(Sha256).ToArray();
        CopySnapshot(source, target);
        using (var oldJournal = OpenJournal(target.PendingOperationsDirectory))
        {
            // Schema 1 accepted this row. The schema 2 CHECK fails after the migration
            // has renamed the old table, so this exercises rollback of partial DDL.
            InsertLegacyPending(oldJournal, LegacyWrite with
            {
                Origin = "https://other.example.test",
                Fingerprint = "invalid"
            });
        }
        var targetHashes = SnapshotFiles(target).Select(Sha256).ToArray();

        var migrated = new SqlitePendingOperationStore(target.PendingOperationsDirectory);
        var readError = await Assert.ThrowsAsync<IOException>(() => migrated.ReadAsync(Origin, Cancel));
        Assert.Equal(19, Assert.IsType<SqliteException>(readError.InnerException).SqliteErrorCode);
        await Assert.ThrowsAsync<IOException>(() => migrated.TryReserveAsync(Operation(12), Cancel));
        Assert.Equal(1L, JournalVersion(target));
        Assert.Equal(targetHashes, SnapshotFiles(target).Select(Sha256));
        Assert.Equal(sourceHashes, SnapshotFiles(source).Select(Sha256));
        await AssertDraftAndLayoutPreserved(target);
    }

    private async Task AssertDraftAndLayoutPreserved(AppPaths paths)
    {
        var drafts = new SqliteLocalDraftStore(paths.DraftDirectory);
        Assert.Equal(LegacyDraft, await drafts.ReadAsync(LegacyDraft.Scope, LegacyDraft.DocumentKey, Cancel));
        Assert.Null(await drafts.ReadAsync(LegacyDraft.Scope with { ActorUserId = 12 }, LegacyDraft.DocumentKey, Cancel));

        var layout = Assert.IsType<WorkspaceLayout>(new WorkspaceLayoutStore(paths.SettingsDirectory).Load());
        Assert.Equal(new[] { "workspace", "sample-b", "settings", "sample-a" }, layout.Tabs);
        Assert.Equal("sample-b", layout.ActiveTab);
        Assert.Equal(new WorkspaceBounds(-330, 72, 990, 640, true), layout.Window);
        Assert.Equal(new[] { "sample-a" }, layout.FloatingTabs);
    }

    private static AppPaths CreateUpgradeSnapshot(string root)
    {
        // Synthetic reconstruction from AD-02B source 741f9caf2c2531804f1316e18f992c4acc647feb:
        // layout and draft format 1, and the pre-migration pending fixture with a WEB4 identity.
        // The historical SQL/JSON is written without using the current production serializers.
        var paths = SnapshotPaths(root);
        Directory.CreateDirectory(paths.SettingsDirectory);
        Directory.CreateDirectory(paths.DraftDirectory);
        Directory.CreateDirectory(paths.PendingOperationsDirectory);
        File.WriteAllText(Path.Combine(paths.SettingsDirectory, "workspace-layout.json"), """
            {"version":1,"tabs":["workspace","sample-b","settings","sample-a"],"activeTab":"sample-b","window":{"x":-330,"y":72,"width":990,"height":640,"maximized":true},"floatingTabs":["sample-a"]}
            """);
        using var draft = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(paths.DraftDirectory, "drafts.sqlite3"),
            Pooling = false
        }.ToString());
        draft.Open();
        Execute(draft, """
            PRAGMA application_id = 1297695826;
            PRAGMA user_version = 1;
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
            """);
        using var insert = draft.CreateCommand();
        insert.CommandText = """
            INSERT INTO local_drafts VALUES
                ('https://example.test', 'Laptop', 11, 'sample-sales', $raw, '42', 'AQAAAAAAAAA=')
            """;
        insert.Parameters.Add("$raw", SqliteType.Blob).Value = Encoding.UTF8.GetBytes(LegacyDraft.RawContent);
        insert.ExecuteNonQuery();
        SeedVersionOneJournal(paths.PendingOperationsDirectory, LegacyWrite);
        return paths;
    }

    private static AppPaths SnapshotPaths(string root) =>
        new(Path.Combine(root, "settings"), Path.Combine(root, "drafts"), Path.Combine(root, "logs"));

    private static string[] SnapshotFiles(AppPaths paths) =>
    [
        Path.Combine(paths.SettingsDirectory, "workspace-layout.json"),
        Path.Combine(paths.DraftDirectory, "drafts.sqlite3"),
        Path.Combine(paths.PendingOperationsDirectory, FileName)
    ];

    private static void CopySnapshot(AppPaths source, AppPaths target)
    {
        // The snapshot producer has closed all database connections. Each uses DELETE
        // journaling, so there are no live sidecars to copy.
        foreach (var (from, to) in SnapshotFiles(source).Zip(SnapshotFiles(target)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to);
        }
    }

    private static long JournalVersion(AppPaths paths)
    {
        using var journal = OpenJournal(paths.PendingOperationsDirectory);
        using var query = journal.CreateCommand();
        query.CommandText = "PRAGMA user_version";
        return (long)query.ExecuteScalar()!;
    }

    private static string Sha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
