using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

internal sealed record UnsavedDraft(string Text, LocalDraft? ExpectedSaved = null, bool CanSaveOverExpected = false);

// The workspace owns this dispatcher-only state until an editor can retry in the original scope.
internal sealed class UnsavedDrafts
{
    private readonly Dictionary<(DraftScope? Scope, string DocumentKey), UnsavedDraft> _drafts = [];

    public bool HasDrafts => _drafts.Count != 0;

    public void Clear() => _drafts.Clear();

    public void Keep(DraftScope? scope, string documentKey, UnsavedDraft draft) =>
        _drafts[(scope, documentKey)] = draft;

    public UnsavedDraft? Take(DraftScope? scope, string documentKey) =>
        _drafts.Remove((scope, documentKey), out var draft) ? draft : null;
}
