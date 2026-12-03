using System.Globalization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

public sealed class SqliteSalesPostDraftStore(SqlitePendingOperationStore journal, SqliteLocalDraftStore drafts)
    : ISalesPostDraftStore
{
    private readonly SqlitePairedDraftTransactions _transactions = new(journal, drafts);

    public Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken)
    {
        Validate(pending, staged, expected);
        return _transactions.TryReserveAsync(pending, staged, expected, cancellationToken);
    }

    public Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Validate(pending, settled, expected);
        return _transactions.TrySettleAsync(pending, settled, expected, commitIfAuthorized, cancellationToken);
    }

    private static void Validate(PendingOperation pending, LocalDraft draft, LocalDraft? expected)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(draft);
        pending.Validate();
        if (pending is not { Protocol: "web5-resolution-v1", Kind: "Sales.Post", TargetId: { } id } ||
            pending.Origin != draft.Scope.Origin || pending.ActorUserId != draft.Scope.ActorUserId ||
            draft.ServerId != id.ToString(CultureInfo.InvariantCulture) ||
            (expected is not null && expected.ServerId != draft.ServerId))
            throw new ArgumentException("The Sales Post identity must match the draft scope and document.", nameof(pending));
    }
}
