using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

// This synthetic editor is dispatcher-owned, including completion and disposal.
internal sealed class SampleEditorViewModel : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private string _text = "";

    public SampleEditorViewModel() => Stopping = _stopping.Token;

    public CancellationToken Stopping { get; }
    public bool IsDisposed => Stopping.IsCancellationRequested;
    public bool IsDirty => Text.Length != 0;

    public string Text
    {
        get => _text;
        set
        {
            if (!IsDisposed && SetProperty(ref _text, value ?? ""))
                OnPropertyChanged(nameof(IsDirty));
        }
    }

    // Producers should honor the token. The wait also ends if a producer ignores it,
    // so a closed editor does not keep its completion callback registered.
    public async Task RunAsync<T>(Func<CancellationToken, Task<T>> work, Action<T> completed)
    {
        if (IsDisposed)
            return;
        try
        {
            var result = await work(Stopping).WaitAsync(Stopping);
            if (!IsDisposed)
                completed(result);
        }
        catch (OperationCanceledException) when (IsDisposed) { }
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        try
        {
            _stopping.Cancel();
        }
        finally
        {
            _stopping.Dispose();
        }
    }
}
