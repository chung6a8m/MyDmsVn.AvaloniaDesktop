using System.Globalization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.LocalStorage.Drafts;

public sealed class SqliteReceiptDraftWriteStore(SqlitePendingOperationStore journal, SqliteLocalDraftStore drafts)
    : IReceiptDraftWriteStore
{
    private readonly SqlitePairedDraftTransactions _transactions = new(journal, drafts);

    public Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken)
    {
        Validate(pending, staged);
        var target = pending.TargetId?.ToString(CultureInfo.InvariantCulture);
        if (staged.ServerId != target || (expected is not null && (expected.ServerId, expected.ServerVersion) !=
                (staged.ServerId, staged.ServerVersion)))
            throw new ArgumentException("The staged receipt must retain the original baseline.", nameof(staged));
        return _transactions.TryReserveAsync(pending, staged, expected, cancellationToken);
    }

    public Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Validate(pending, settled);
        var target = pending.TargetId?.ToString(CultureInfo.InvariantCulture);
        if (expected.ServerId != target || (target is not null && settled.ServerId != target) ||
            (settled.ServerId is { } id && (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
                parsed <= 0 || parsed.ToString(CultureInfo.InvariantCulture) != id)))
            throw new ArgumentException("The settled receipt must belong to the reserved document.", nameof(settled));
        return _transactions.TrySettleAsync(pending, settled, expected, commitIfAuthorized, cancellationToken);
    }

    private static void Validate(PendingOperation pending, LocalDraft draft)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(draft);
        pending.Validate();
        if (pending is not { Protocol: "web5-resolution-v1", Kind: "Receipt.Create" or "Receipt.Update" or "Receipt.Post" } ||
            pending.Origin != draft.Scope.Origin || pending.ActorUserId != draft.Scope.ActorUserId ||
            !draft.DocumentKey.StartsWith(ReceiptDrafts.KeyPrefix, StringComparison.Ordinal))
            throw new ArgumentException("The receipt identity must match the draft scope.", nameof(pending));
    }
}
