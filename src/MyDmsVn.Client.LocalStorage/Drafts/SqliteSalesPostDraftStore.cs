using System.Globalization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

public sealed class SqliteSalesPostDraftStore(SqlitePendingOperationStore journal, SqliteLocalDraftStore drafts)
    : ISalesPostDraftStore
{
    public Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken)
    {
        byte[] rawContent = Encode(pending, staged, expected);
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

    public Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(commitIfAuthorized);
        byte[] rawContent = Encode(pending, settled, expected);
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

    private static byte[] Encode(PendingOperation pending, LocalDraft draft, LocalDraft? expected)
    {
        ArgumentNullException.ThrowIfNull(pending);
        byte[] rawContent = SqliteLocalDraftStore.EncodeForSave(draft, expected);
        pending.Validate();
        if (pending is not { Protocol: "web5-resolution-v1", Kind: "Sales.Post", TargetId: { } id } ||
            pending.Origin != draft.Scope.Origin || pending.ActorUserId != draft.Scope.ActorUserId ||
            draft.ServerId != id.ToString(CultureInfo.InvariantCulture) ||
            (expected is not null && expected.ServerId != draft.ServerId))
            throw new ArgumentException("The Sales Post identity must match the draft scope and document.", nameof(pending));
        return rawContent;
    }
}
