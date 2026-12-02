using System.Globalization;
using System.Text;

namespace MyDmsVn.Client.Platform;

public enum DiagnosticEvent
{
    Startup,
    Shutdown,
    StartupFailed,
    UnhandledError,
    SessionLogoutAcknowledged,
    SessionRevocationUnconfirmed,
    SessionRevocationTimedOut
}

public sealed class SafeDiagnostics(AppPaths paths)
{
    private const int MaxLogBytes = 64 * 1024;

    // No message, exception, path, or document data can enter the event record.
    public bool Record(DiagnosticEvent eventCode)
    {
        var code = eventCode switch
        {
            DiagnosticEvent.Startup => "startup",
            DiagnosticEvent.Shutdown => "shutdown",
            DiagnosticEvent.StartupFailed => "startup-failed",
            DiagnosticEvent.UnhandledError => "unhandled-error",
            DiagnosticEvent.SessionLogoutAcknowledged => "session-logout-acknowledged",
            DiagnosticEvent.SessionRevocationUnconfirmed => "session-revocation-unconfirmed",
            DiagnosticEvent.SessionRevocationTimedOut => "session-revocation-timed-out",
            _ => null
        };
        if (code is null)
            return false;

        var line = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{DateTimeOffset.UtcNow:O}\t{code}\n"));
        try
        {
            Directory.CreateDirectory(paths.LogDirectory);
            using var stream = new FileStream(Path.Combine(paths.LogDirectory, "runtime.log"),
                FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            if (stream.Length > MaxLogBytes - line.Length)
                return false;

            stream.Seek(0, SeekOrigin.End);
            stream.Write(line);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
