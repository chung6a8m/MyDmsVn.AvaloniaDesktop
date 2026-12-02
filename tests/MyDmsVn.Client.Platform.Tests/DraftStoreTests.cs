using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.LocalStorage.Drafts;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class DraftStoreTests
{
    private static readonly DraftScope Scope = new("https://example.test", "Laptop", 11);
    private CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RestoresRawInvalidTextAndServerBaselineAcrossOpen()
    {
        using var directory = new ScratchDirectory();
        var draft = new LocalDraft(Scope, "sample-sales", " 07,00…\r\n-1,", "42", "AQAAAAAAAAA=");
        await new SqliteLocalDraftStore(directory.Path).SaveAsync(draft, Cancel);

        var reopened = new SqliteLocalDraftStore(directory.Path);
        Assert.Equal(draft, await reopened.ReadAsync(Scope, draft.DocumentKey, Cancel));

        var edited = draft with { RawContent = "\tstill incomplete…\n" };
        await reopened.SaveAsync(edited, Cancel);
        Assert.Equal(edited, await reopened.ReadAsync(Scope, draft.DocumentKey, Cancel));
    }

    [Fact]
    public async Task ConcurrentStoresCannotOverwriteAnotherEditorsPendingCorrelation()
    {
        using var directory = new ScratchDirectory();
        var first = new SqliteLocalDraftStore(directory.Path);
        var second = new SqliteLocalDraftStore(directory.Path);
        var initial = new LocalDraft(Scope, "sales/concurrent", "initial raw", "42", "AQAAAAAAAAA=");
        Assert.True(await first.TrySaveAsync(initial, null, Cancel));
        Assert.False(await second.TrySaveAsync(initial with { RawContent = "different new raw" }, null, Cancel));
        var baseline = await second.ReadAsync(Scope, initial.DocumentKey, Cancel);
        Assert.Equal(initial, baseline);

        var one = initial with { RawContent = "draft with pending intent 1" };
        var two = initial with { RawContent = "draft with pending intent 2" };
        var saved = await Task.WhenAll(first.TrySaveAsync(one, baseline, Cancel), second.TrySaveAsync(two, baseline, Cancel));
        Assert.Single(saved, succeeded => succeeded);
        var winner = saved[0] ? one : two;
        Assert.Equal(winner, await first.ReadAsync(Scope, initial.DocumentKey, Cancel));

        Assert.False(await second.TrySaveAsync(initial with { RawContent = "stale local save" }, initial, Cancel));
        Assert.Equal(winner, await second.ReadAsync(Scope, initial.DocumentKey, Cancel));
        var settled = winner with { ServerVersion = "AgAAAAAAAAA=", RawContent = "reconciled" };
        Assert.True(await first.TrySaveAsync(settled, winner, Cancel));
        Assert.Equal(settled, await second.ReadAsync(Scope, initial.DocumentKey, Cancel));
    }

    [Fact]
    public async Task DeleteByOneActorAndProfileDoesNotAffectOtherDrafts()
    {
        using var directory = new ScratchDirectory();
        var store = new SqliteLocalDraftStore(directory.Path);
        var first = new LocalDraft(Scope, "same-document", "first", null, null);
        var differentProfile = first with { Scope = Scope with { Profile = "Other" }, RawContent = "second" };
        var differentActor = first with { Scope = Scope with { ActorUserId = 12 }, RawContent = "third" };
        foreach (var draft in new[] { first, differentProfile, differentActor })
            await store.SaveAsync(draft, Cancel);

        await store.DeleteAsync(Scope, first.DocumentKey, Cancel);
        Assert.Null(await store.ReadAsync(Scope, first.DocumentKey, Cancel));
        Assert.Equal(differentProfile, await store.ReadAsync(differentProfile.Scope, first.DocumentKey, Cancel));
        Assert.Equal(differentActor, await store.ReadAsync(differentActor.Scope, first.DocumentKey, Cancel));
    }

    [Fact]
    public async Task CancellationDoesNotReplacePreviouslySavedDraft()
    {
        using var directory = new ScratchDirectory();
        var store = new SqliteLocalDraftStore(directory.Path);
        var draft = new LocalDraft(Scope, "sample-sales", "first", null, null);
        await store.SaveAsync(draft, Cancel);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.SaveAsync(draft with { RawContent = "second" }, cancelled.Token));
        Assert.Equal(draft, await store.ReadAsync(Scope, draft.DocumentKey, Cancel));
    }
}
