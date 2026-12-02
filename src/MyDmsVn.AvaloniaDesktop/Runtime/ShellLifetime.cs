using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Runtime;

internal sealed class ShellLifetime(SafeDiagnostics diagnostics) : IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private bool _disposed;
    private CancellationToken? _token;

    public CancellationToken Stopping => _token ??= _stopping.Token;

    public Task RecordStartupAsync(Action<bool> onCompleted)
    {
        var recorded = false;
        return RunAsync(token => Task.Run(() => recorded = diagnostics.Record(DiagnosticEvent.Startup), token),
            () => onCompleted(recorded));
    }

    // The shell invokes this on its dispatcher. The continuation and Stop share that dispatcher.
    public async Task RunAsync(Func<CancellationToken, Task> work, Action onCompleted)
    {
        var token = Stopping;
        if (token.IsCancellationRequested)
            return;
        try
        {
            await work(token);
            if (!token.IsCancellationRequested)
                onCompleted();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            diagnostics.Record(DiagnosticEvent.UnhandledError);
        }
    }

    public void Stop()
    {
        if (!_disposed)
            _stopping.Cancel();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _ = Stopping;
        Stop();
        _disposed = true;
        _stopping.Dispose();
    }
}
