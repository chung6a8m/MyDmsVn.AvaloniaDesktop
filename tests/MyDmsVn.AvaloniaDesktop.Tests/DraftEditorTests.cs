using Avalonia.Headless.XUnit;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class DraftEditorTests
{
    private static readonly DraftScope First = new("https://example.test", "Office", 7);
    private static readonly DraftScope Other = new("https://example.test", "Office", 8);
    private const string Raw = " 1,25 \r\n  sản phẩm  ";

    [AvaloniaFact]
    public async Task RestoreIsExplicitAndScopedToTheAdmittedActorAndProfile()
    {
        var store = new DraftStore();
        using (var first = new SampleEditorViewModel(store, "sample-a"))
        {
            await first.SetScopeAsync(First);
            first.Text = Raw;
            Assert.True(first.IsDirty);
            Assert.True(await first.SaveAsync());
            Assert.False(first.IsDirty);
        }

        using var reopened = new SampleEditorViewModel(store, "sample-a");
        await reopened.SetScopeAsync(Other);
        Assert.False(reopened.HasSavedDraft);
        await reopened.SetScopeAsync(First with { Profile = "Another profile" });
        Assert.False(reopened.HasSavedDraft);
        await reopened.SetScopeAsync(First);
        Assert.True(reopened.HasSavedDraft);
        Assert.Empty(reopened.Text);
        Assert.False(reopened.CanEdit);
        await reopened.RestoreAsync();
        Assert.Equal(Raw, reopened.Text);
        Assert.False(reopened.IsDirty);

        await reopened.SetScopeAsync(Other);
        Assert.Empty(reopened.Text);
        Assert.False(reopened.HasSavedDraft);

        await reopened.SetScopeAsync(First);
        Assert.True(await reopened.DeleteAsync());
        Assert.False(reopened.HasSavedDraft);
        Assert.Null(await store.ReadAsync(First, "sample-a", default));
    }

    [AvaloniaFact]
    public async Task SigningInWithScratchRequiresAnExplicitChoiceBeforeReplacingSavedText()
    {
        var store = new DraftStore();
        await store.SaveAsync(new LocalDraft(First, "sample-a", "saved before login", null, null), default);
        using var editor = new SampleEditorViewModel(store, "sample-a");
        editor.Text = Raw;
        await editor.SetScopeAsync(First);

        Assert.Equal(Raw, editor.Text);
        Assert.True(editor.CanReplaceSavedDraft);
        Assert.False(await editor.SaveAsync());
        Assert.Equal("saved before login", (await store.ReadAsync(First, "sample-a", default))!.RawContent);
        Assert.True(await editor.SaveAsync(replaceSavedDraft: true));
        Assert.Equal(Raw, (await store.ReadAsync(First, "sample-a", default))!.RawContent);
        Assert.False(editor.IsDirty);
    }

    [AvaloniaFact]
    public async Task AutosaveCoalescesChangesAndDoesNotReportFailedSaveAsDurable()
    {
        var store = new DraftStore();
        using var editor = new SampleEditorViewModel(store, "sample-a", TimeSpan.FromMilliseconds(30));
        await editor.SetScopeAsync(First);
        editor.Text = " intermediate ";
        editor.Text = Raw;
        await store.Saved.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(Raw, (await store.ReadAsync(First, "sample-a", default))!.RawContent);
        Assert.Equal(1, store.SaveAttempts);
        Assert.False(editor.IsDirty);

        store.FailSave = true;
        editor.Text = "local edits";
        Assert.False(await editor.SaveAsync());
        Assert.True(editor.IsDirty);
        Assert.Equal(ShellText.Get("DraftSaveFailed"), editor.DraftStatus);
        Assert.Equal(Raw, (await store.ReadAsync(First, "sample-a", default))!.RawContent);
    }

    [AvaloniaFact]
    public async Task RevertingAnEditWhileItsSaveRunsStillFlushesTheRevertedText()
    {
        var store = new DraftStore();
        using var editor = new SampleEditorViewModel(store, "sample-a");
        await editor.SetScopeAsync(First);
        editor.Text = "original";
        Assert.True(await editor.SaveAsync());

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.SaveHold = release.Task;
        editor.Text = "intermediate";
        var saving = editor.SaveAsync();
        Assert.False(saving.IsCompleted);
        editor.Text = "original";
        Assert.True(editor.IsDirty);
        var closing = editor.SaveAsync();
        Assert.False(closing.IsCompleted);
        release.SetResult();

        Assert.True(await saving);
        Assert.True(await closing);
        Assert.False(editor.IsDirty);
        Assert.Equal("original", (await store.ReadAsync(First, "sample-a", default))!.RawContent);
    }

    [AvaloniaFact]
    public async Task FailedSaveAndActorChangeKeepRawTextForItsOriginalActor()
    {
        var store = new DraftStore();
        await store.SaveAsync(new LocalDraft(First, "sample-a", "older", null, null), default);
        using var editor = new SampleEditorViewModel(store, "sample-a");
        await editor.SetScopeAsync(First);
        await editor.RestoreAsync();
        editor.Text = Raw;
        store.FailSave = true;
        Assert.False(await editor.SaveAsync());

        await editor.SetScopeAsync(null);
        await editor.SetScopeAsync(Other);
        Assert.Empty(editor.Text);
        Assert.False(editor.IsDirty);
        Assert.False(editor.HasSavedDraft);

        await editor.SetScopeAsync(First);
        Assert.Equal(Raw, editor.Text);
        Assert.True(editor.IsDirty);
        Assert.Equal("older", (await store.ReadAsync(First, "sample-a", default))!.RawContent);
        store.FailSave = false;
        Assert.True(await editor.SaveAsync());
        Assert.Equal(Raw, (await store.ReadAsync(First, "sample-a", default))!.RawContent);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActorChangeKeepsTheUnresolvedScratchAndSavedDraftSeparate(bool initialReadFails)
    {
        var store = new DraftStore();
        await store.SaveAsync(new LocalDraft(First, "sample-a", "saved before login", null, null), default);
        using var editor = new SampleEditorViewModel(store, "sample-a");
        editor.Text = Raw;
        store.FailRead = initialReadFails;
        await editor.SetScopeAsync(First);
        Assert.Equal(!initialReadFails, editor.CanReplaceSavedDraft);
        store.FailRead = false;

        await editor.SetScopeAsync(Other);
        Assert.Empty(editor.Text);
        Assert.False(editor.HasSavedDraft);
        await editor.SetScopeAsync(First);
        Assert.Equal(Raw, editor.Text);
        Assert.True(editor.CanReplaceSavedDraft);
        Assert.False(await editor.SaveAsync());
        Assert.Equal("saved before login", (await store.ReadAsync(First, "sample-a", default))!.RawContent);
    }

    [AvaloniaFact]
    public async Task LateReadFromPreviousActorCannotChangeTheCurrentEditor()
    {
        var store = new DraftStore();
        using var editor = new SampleEditorViewModel(store, "sample-a");
        var held = new TaskCompletionSource<LocalDraft?>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.HeldRead = held;
        var oldScope = editor.SetScopeAsync(First);
        store.HeldRead = null;
        await editor.SetScopeAsync(Other);
        editor.Text = "other actor";
        held.SetResult(new LocalDraft(First, "sample-a", Raw, null, null));
        await oldScope;
        Assert.Equal("other actor", editor.Text);
        Assert.False(editor.HasSavedDraft);
    }

    private sealed class DraftStore : ILocalDraftStore
    {
        private readonly Dictionary<(DraftScope, string), LocalDraft> _drafts = [];
        public TaskCompletionSource Saved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<LocalDraft?>? HeldRead { get; set; }
        public bool FailSave { get; set; }
        public bool FailRead { get; set; }
        public Task SaveHold { get; set; } = Task.CompletedTask;
        public int SaveAttempts { get; private set; }

        public Task<LocalDraft?> ReadAsync(DraftScope scope, string key, CancellationToken token)
        {
            if (FailRead)
                throw new IOException();
            return HeldRead?.Task ?? Task.FromResult(_drafts.GetValueOrDefault((scope, key)));
        }

        public async Task SaveAsync(LocalDraft draft, CancellationToken token)
        {
            SaveAttempts++;
            if (FailSave)
                throw new IOException();
            await SaveHold.WaitAsync(token);
            _drafts[(draft.Scope, draft.DocumentKey)] = draft;
            Saved.TrySetResult();
        }

        public Task DeleteAsync(DraftScope scope, string key, CancellationToken token)
        {
            _drafts.Remove((scope, key));
            return Task.CompletedTask;
        }
    }
}
