using System.Globalization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.GoodsReceipts;

public interface IReceiptDraftWriteStore
{
    Task<bool> TryReserveAsync(PendingOperation pending, LocalDraft staged, LocalDraft? expected,
        CancellationToken cancellationToken);
    Task<bool> TrySettleAsync(PendingOperation pending, LocalDraft settled, LocalDraft expected,
        Func<Action, bool> commitIfAuthorized, CancellationToken cancellationToken);
}

public sealed class ReceiptDraftWrite(DraftScope scope, string key, ReceiptEdit snapshot, ReceiptEdit? expected)
{
    internal DraftScope Scope { get; } = scope;
    internal string Key { get; } = key;
    internal ReceiptEdit Snapshot { get; } = snapshot with { Lines = Array.AsReadOnly(snapshot.Lines.ToArray()) };
    internal ReceiptEdit? Expected { get; } = expected is null ? null :
        expected with { Lines = Array.AsReadOnly(expected.Lines.ToArray()) };

    // The caller can adopt the last completed durable transition after a dispatch or recovery check.
    public ReceiptEdit? Saved { get; internal set; }
}

internal sealed class ReceiptDraftPersistence(IReceiptDraftWriteStore store, ReceiptDraftWrite draft,
    ReceiptSubmission? submission = null) : IPairedWritePersistence
{
    public async Task<bool> TryReserveAsync(PendingOperation pending, CancellationToken cancellationToken)
    {
        if (draft.Snapshot.PendingIdentity is not null || draft.Expected?.PendingIdentity is not null || draft.Snapshot.IsPosted)
            return false;
        var staged = draft.Snapshot with { PendingIdentity = pending, PendingSubmission = submission };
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

        var settled = evidence.State switch
        {
            OperationOutcomeState.CertifiedNotExecuted =>
                expected with
                {
                    PendingIdentity = null,
                    PendingSubmission = null,
                    NeedsServerReview = expected.ReceiptId.HasValue
                },
            OperationOutcomeState.Committed when evidence.Receipt is { } receipt && expected.PendingSubmission is { } sent =>
                ReceiptEdit.ApplyCommitted(expected, sent, receipt),
            OperationOutcomeState.Committed when evidence.ReceiptPost is { } post && evidence.Identity.Kind == "Receipt.Post" =>
                expected with
                {
                    IsPosted = true,
                    PendingIdentity = null,
                    PostedAtUtc = post.PostedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
                        CultureInfo.InvariantCulture)
                },
            _ => null
        };
        if (settled is null || !await store.TrySettleAsync(evidence.Identity, Serialize(settled), Serialize(expected),
                commitIfAuthorized, cancellationToken).ConfigureAwait(false))
            return false;

        draft.Saved = settled;
        return true;
    }

    private LocalDraft Serialize(ReceiptEdit edit) => ReceiptDrafts.ToLocalDraft(draft.Scope, draft.Key, edit);
}
