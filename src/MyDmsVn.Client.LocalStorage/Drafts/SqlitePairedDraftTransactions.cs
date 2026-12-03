using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

internal sealed class SqlitePairedDraftTransactions(SqlitePendingOperationStore journal, SqliteLocalDraftStore drafts)
{
    internal Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken)
    {
        byte[] rawContent = SqliteLocalDraftStore.EncodeForSave(staged, expected);
        return journal.Database.RunWithDraftsAsync(drafts.Database, (connection, transaction) =>
        {
            if (!SqlitePendingOperationStore.TryInsert(connection, transaction, pending) ||
                !SqliteLocalDraftStore.SaveAttached(connection, transaction, staged, expected, rawContent))
                return false;

            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return true;
        }, cancellationToken);
    }

    internal Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commitIfAuthorized);
        byte[] rawContent = SqliteLocalDraftStore.EncodeForSave(settled, expected);
        return journal.Database.RunWithDraftsAsync(drafts.Database, (connection, transaction) =>
        {
            if (!SqlitePendingOperationStore.TryDeleteExact(connection, transaction, pending) ||
                !SqliteLocalDraftStore.SaveAttached(connection, transaction, settled, expected, rawContent))
                return false;

            // Both writes are tentative until the current authorized session commits.
            return commitIfAuthorized(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
            });
        }, cancellationToken);
    }
}
