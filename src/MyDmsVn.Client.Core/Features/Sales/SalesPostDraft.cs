using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.Sales;

public interface ISalesPostDraftStore
{
    Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken);
    Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken);
}

public sealed class SalesPostDraft(DraftScope scope, string key, SalesEdit snapshot, SalesEdit? expected)
{
    internal DraftScope Scope { get; } = scope;
    internal string Key { get; } = key;
    internal SalesEdit Snapshot { get; } = snapshot;
    internal SalesEdit? Expected { get; } = expected;

    // The caller observes only completed durable transitions.
    public SalesEdit? Saved { get; internal set; }
}

internal sealed class SalesPostPersistence(ISalesPostDraftStore store, SalesPostDraft draft) : IPairedWritePersistence
{
    public async Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
    {
        if (draft.Snapshot.PendingIdentity is not null || draft.Snapshot.IsPosted)
            return false;
        var staged = draft.Snapshot with { PendingIdentity = pending };
        var expected = draft.Expected is null ? null : Serialize(draft.Expected);
        if (!await store.TryReserveAsync(pending, Serialize(staged), expected, cancellationToken).ConfigureAwait(false))
            return false;
        draft.Saved = staged;
        return true;
    }

    public async Task<bool> TrySettleAsync(OperationEvidence evidence, Func<Action, bool> commitIfAuthorized,
        CancellationToken cancellationToken)
    {
        var expected = draft.Saved ?? draft.Expected;
        if (expected?.PendingIdentity != evidence.Identity)
            return false;

        var settled = expected with { PendingIdentity = null };
        if (evidence.State == OperationOutcomeState.Committed && evidence.SalesPost is { } receipt)
            settled = settled with { IsPosted = true, OriginalVersion = receipt.Version };

        if (!await store.TrySettleAsync(evidence.Identity, Serialize(settled), Serialize(expected),
            commitIfAuthorized, cancellationToken).ConfigureAwait(false))
            return false;
        draft.Saved = settled;
        return true;
    }

    private LocalDraft Serialize(SalesEdit edit) => SalesDrafts.ToLocalDraft(draft.Scope, draft.Key, edit);
}
