using CommunityToolkit.Mvvm.ComponentModel;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

// The dispatcher owns editor state. The write gate orders saves and deletes, including at an actor change.
internal sealed class SampleEditorViewModel : ObservableObject, IDisposable
{
    private readonly ILocalDraftStore _store;
    private readonly string _documentKey;
    private readonly UnsavedDrafts _unsaved;
    private readonly TimeSpan _debounce;
    private readonly CancellationTokenSource _stopping = new();
    private readonly SemaphoreSlim _writeGate = new(1);
    private DraftAttachment? _attachment;
    private bool _scopeInitialized;
    private CancellationTokenSource? _autosave;
    private string _text = "";
    private string _baseline = "";
    private string _draftStatus = ShellText.Get("DraftSignIn");

    public SampleEditorViewModel(ILocalDraftStore store, string documentKey, TimeSpan? debounce = null,
        UnsavedDrafts? unsaved = null)
    {
        _store = store;
        _documentKey = documentKey;
        _unsaved = unsaved ?? new UnsavedDrafts();
        _debounce = debounce ?? TimeSpan.FromMilliseconds(650);
        Stopping = _stopping.Token;
    }

    public CancellationToken Stopping { get; }
    public bool IsDisposed => Stopping.IsCancellationRequested;
    public bool IsDirty => _attachment?.Recovered is not null || Text != _baseline ||
        (_attachment?.SavingContent is { } saving && Text != saving);
    public bool HasSavedDraft => _attachment?.Saved is not null;
    public bool CanEdit => _attachment is not { Loading: true } and not { AwaitingRestore: true } and not { Deleting: true };
    public bool CanSave => _attachment is { Loading: false, AwaitingRestore: false, Busy: false } && IsDirty;
    public bool CanReplaceSavedDraft => _attachment is { Loading: false, AwaitingRestore: true, Busy: false } && IsDirty;
    public bool CanRequestSave => CanSave || CanReplaceSavedDraft;
    public bool CanRestore => _attachment is { Busy: false, Loading: false } draft && (draft.AwaitingRestore || draft.ReadFailed);
    public bool CanDelete => _attachment is { Saved: not null, Busy: false, Loading: false };
    public string DraftStatus
    {
        get => _draftStatus;
        private set => SetProperty(ref _draftStatus, value);
    }

    public string Text
    {
        get => _text;
        set
        {
            if (IsDisposed || !CanEdit || !SetProperty(ref _text, value ?? ""))
                return;
            NotifyState();
            ScheduleAutosave();
        }
    }

    public async Task SetScopeAsync(DraftScope? scope)
    {
        if (IsDisposed || (_scopeInitialized && _attachment?.Scope == scope))
            return;

        _scopeInitialized = true;
        CancelAutosave();
        var prior = _attachment;
        if (prior is not null && IsDirty)
        {
            var saved = prior.Recovered is { } recovered
                ? recovered with { Text = Text }
                : new UnsavedDraft(Text, prior.Saved,
                    CanSaveOverExpected: prior is { Loading: false, ReadFailed: false, AwaitingRestore: false, Deleting: false });
            _unsaved.Keep(prior.Scope, _documentKey, saved);
        }

        prior?.Dispose();
        var resumed = _unsaved.Take(scope, _documentKey);
        // An editor in the signed-out scope has already taken this document's scratch.
        // Return that scratch while a parked actor draft takes its place in the editor.
        if (scope is not null && prior is null && resumed is not null && IsDirty)
            _unsaved.Keep(null, _documentKey, new UnsavedDraft(Text));

        var current = scope is null ? null : new DraftAttachment(scope, Stopping) { Recovered = resumed };
        _attachment = current;
        if (prior is not null || resumed is not null)
        {
            _baseline = "";
            SetProperty(ref _text, resumed?.Text ?? "", nameof(Text));
        }
        SetStatus(current is null ? "DraftSignIn" : "DraftReading");
        NotifyState();

        if (current is not null && IsCurrent(current))
        {
            await LoadAsync(current);
            if (IsCurrent(current) && resumed is null && IsDirty)
                ScheduleAutosave();
        }
    }

    public async Task RestoreAsync()
    {
        if (!CanRestore || _attachment is not { } draft || IsDisposed)
            return;
        if (draft.ReadFailed)
            await LoadAsync(draft);
        if (!IsCurrent(draft) || !draft.AwaitingRestore || draft.Saved is not { } saved)
            return;
        draft.AwaitingRestore = false;
        ReplaceContent(saved.RawContent);
        SetStatus("DraftSaved");
        NotifyState();
    }

    public async Task<bool> SaveAsync(bool replaceSavedDraft = false)
    {
        CancelAutosave();
        if (!IsDirty)
            return true;
        if (_attachment is not { } draft || IsDisposed)
            return false;
        if (draft.ActiveSave is { IsCompleted: false } active)
        {
            if (!await active || !IsCurrent(draft))
                return false;
            if (!IsDirty)
                return true;
        }
        if (!CanSave && !(replaceSavedDraft && CanReplaceSavedDraft))
            return false;

        var save = SaveSnapshotAsync(draft, replaceSavedDraft);
        draft.ActiveSave = save;
        return await save;
    }

    private async Task<bool> SaveSnapshotAsync(DraftAttachment draft, bool replaceSavedDraft)
    {
        if (draft.ReadFailed)
            await LoadAsync(draft);
        if (!IsCurrent(draft) || PendingSave(draft, replaceSavedDraft) is not { } snapshot)
            return false;

        draft.Busy = true;
        draft.SavingContent = snapshot.RawContent;
        SetStatus("DraftSaving");
        NotifyState();
        try
        {
            await WriteAsync(snapshot, draft.Token);
            if (!IsCurrent(draft))
                return false;
            draft.Saved = snapshot;
            draft.AwaitingRestore = false;
            _baseline = snapshot.RawContent;
            SetStatus("DraftSaved");
            return true;
        }
        catch (Exception error) when (IsStoreFailure(error) || error is OperationCanceledException)
        {
            if (IsCurrent(draft))
                SetStatus("DraftSaveFailed");
            return false;
        }
        finally
        {
            draft.Busy = false;
            draft.SavingContent = null;
            if (IsCurrent(draft))
            {
                NotifyState();
                if (IsDirty && Text != snapshot.RawContent)
                    ScheduleAutosave();
            }
        }
    }

    public async Task<bool> DeleteAsync()
    {
        if (!CanDelete || _attachment is not { } draft || IsDisposed)
            return false;
        CancelAutosave();
        draft.Busy = true;
        draft.Deleting = true;
        NotifyState();
        try
        {
            var token = draft.Token;
            await _writeGate.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                await _store.DeleteAsync(draft.Scope, _documentKey, token);
            }
            finally
            {
                _writeGate.Release();
            }
            if (!IsCurrent(draft))
                return false;
            draft.Saved = null;
            draft.AwaitingRestore = false;
            ReplaceContent("");
            SetStatus("DraftDeleted");
            return true;
        }
        catch (Exception error) when (IsStoreFailure(error) || error is OperationCanceledException)
        {
            if (IsCurrent(draft))
                SetStatus("DraftDeleteFailed");
            return false;
        }
        finally
        {
            draft.Busy = false;
            draft.Deleting = false;
            if (IsCurrent(draft))
                NotifyState();
        }
    }

    private async Task LoadAsync(DraftAttachment draft)
    {
        draft.Loading = true;
        SetStatus("DraftReading");
        NotifyState();
        try
        {
            // A save already in flight can still be finishing for the detached scope.
            var token = draft.Token;
            await _writeGate.WaitAsync(token);
            try
            {
                var saved = await _store.ReadAsync(draft.Scope, _documentKey, token).WaitAsync(token);
                if (!IsCurrent(draft))
                    return;
                var recovered = draft.Recovered;
                if (recovered is not null)
                {
                    _baseline = saved?.RawContent ?? "";
                    draft.Recovered = null;
                }

                draft.Saved = saved;
                draft.AwaitingRestore = saved is not null && (recovered is null ||
                    (IsDirty && !(recovered.CanSaveOverExpected && recovered.ExpectedSaved == saved)));
                draft.ReadFailed = false;
                SetStatus(DraftLoadStatus(draft, recovered is not null));
            }
            finally
            {
                _writeGate.Release();
            }
        }
        catch (Exception error) when (IsStoreFailure(error) || error is OperationCanceledException)
        {
            if (IsCurrent(draft))
            {
                draft.ReadFailed = true;
                SetStatus("DraftReadFailed");
            }
        }
        finally
        {
            draft.Loading = false;
            if (IsCurrent(draft))
                NotifyState();
        }
    }

    private string DraftLoadStatus(DraftAttachment draft, bool resumed)
    {
        if (draft.AwaitingRestore)
            return IsDirty ? "DraftChooseExisting" : "DraftReadyToRestore";
        if (resumed && IsDirty)
            return "DraftResumedUnsaved";
        return draft.Saved is null ? "DraftReady" : "DraftSaved";
    }

    private LocalDraft? PendingSave(DraftAttachment draft, bool replaceSavedDraft = false) =>
        draft is { Loading: false, ReadFailed: false, Deleting: false } && (!draft.AwaitingRestore || replaceSavedDraft)
            ? new(draft.Scope, _documentKey, Text, draft.Saved?.ServerId, draft.Saved?.ServerVersion)
            : null;

    private async Task WriteAsync(LocalDraft snapshot, CancellationToken token)
    {
        await _writeGate.WaitAsync(token);
        try
        {
            await _store.SaveAsync(snapshot, token);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private void ScheduleAutosave()
    {
        CancelAutosave();
        if (CanSave && _attachment is { ReadFailed: false } draft)
            _ = DebounceSaveAsync(draft);
    }

    private async Task DebounceSaveAsync(DraftAttachment draft)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(draft.Token);
        _autosave = timer;
        try
        {
            await Task.Delay(_debounce, timer.Token);
            if (!timer.IsCancellationRequested && IsCurrent(draft))
            {
                _autosave = null;
                await SaveAsync();
            }
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_autosave, timer))
                _autosave = null;
        }
    }

    private bool IsCurrent(DraftAttachment draft) =>
        !IsDisposed && ReferenceEquals(_attachment, draft);

    private void ReplaceContent(string text)
    {
        _baseline = text;
        SetProperty(ref _text, text, nameof(Text));
    }

    private static bool IsStoreFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException;

    private void NotifyState()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(HasSavedDraft));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanReplaceSavedDraft));
        OnPropertyChanged(nameof(CanRequestSave));
        OnPropertyChanged(nameof(CanRestore));
        OnPropertyChanged(nameof(CanDelete));
    }

    private void SetStatus(string resource) => DraftStatus = ShellText.Get(resource);

    private void CancelAutosave()
    {
        var timer = _autosave;
        _autosave = null;
        timer?.Cancel();
    }

    // Producers should honor the token. The wait also ends if a producer ignores it,
    // so a closed editor does not keep its completion callback registered.
    public async Task RunAsync<T>(Func<CancellationToken, Task<T>> work, Action<T> completed)
    {
        if (IsDisposed)
            return;
        var draft = _attachment;
        var token = draft?.Token ?? Stopping;
        try
        {
            var result = await work(token).WaitAsync(token);
            if (!IsDisposed && ReferenceEquals(_attachment, draft))
                completed(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        _attachment?.Dispose();
        _stopping.Cancel();
        _stopping.Dispose();
    }

    private sealed class DraftAttachment(DraftScope scope, CancellationToken stopping) : IDisposable
    {
        private readonly CancellationTokenSource _lifetime = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        public DraftScope Scope { get; } = scope;
        public CancellationToken Token => _lifetime.Token;
        public LocalDraft? Saved { get; set; }
        public UnsavedDraft? Recovered { get; set; }
        public bool Loading { get; set; } = true;
        public bool ReadFailed { get; set; }
        public bool AwaitingRestore { get; set; }
        public bool Busy { get; set; }
        public bool Deleting { get; set; }
        public string? SavingContent { get; set; }
        public Task<bool>? ActiveSave { get; set; }

        public void Dispose()
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
