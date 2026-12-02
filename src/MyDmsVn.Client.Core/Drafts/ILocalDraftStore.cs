using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Drafts;

public sealed record DraftScope(string Origin, string Profile, int ActorUserId)
{
    public void Validate()
    {
        if (!PendingOperation.IsCanonicalOrigin(Origin) || string.IsNullOrWhiteSpace(Profile)
            || Profile.Length > 128 || Profile.Any(char.IsControl) || ActorUserId <= 0)
            throw new ArgumentException("Invalid draft scope.");
    }
}

public sealed record LocalDraft(DraftScope Scope, string DocumentKey, string RawContent,
    string? ServerId, string? ServerVersion);

public interface ILocalDraftStore
{
    Task<LocalDraft?> ReadAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken);
    Task SaveAsync(LocalDraft draft, CancellationToken cancellationToken);
    Task DeleteAsync(DraftScope scope, string documentKey, CancellationToken cancellationToken);
}
