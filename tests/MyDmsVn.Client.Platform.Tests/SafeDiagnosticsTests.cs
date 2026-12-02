using MyDmsVn.Client.Platform;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class SafeDiagnosticsTests
{
    [Fact]
    public void PersistsOnlyTimestampAndAllowlistedCode()
    {
        using var scratch = new ScratchDirectory();
        var paths = PathsIn(scratch.Path);
        var diagnostics = new SafeDiagnostics(paths);

        Assert.False(diagnostics.Record((DiagnosticEvent)999));
        Assert.False(Directory.Exists(paths.LogDirectory));
        Assert.True(diagnostics.Record(DiagnosticEvent.Startup));
        Assert.True(diagnostics.Record(DiagnosticEvent.UnhandledError));
        Assert.True(diagnostics.Record(DiagnosticEvent.Shutdown));
        Assert.True(diagnostics.Record(DiagnosticEvent.SessionLogoutAcknowledged));
        Assert.True(diagnostics.Record(DiagnosticEvent.SessionRevocationUnconfirmed));
        Assert.True(diagnostics.Record(DiagnosticEvent.SessionRevocationTimedOut));

        var log = Assert.Single(Directory.GetFiles(paths.LogDirectory));
        var lines = File.ReadAllLines(log);
        Assert.Collection(lines,
            line => AssertLine(line, "startup"),
            line => AssertLine(line, "unhandled-error"),
            line => AssertLine(line, "shutdown"),
            line => AssertLine(line, "session-logout-acknowledged"),
            line => AssertLine(line, "session-revocation-unconfirmed"),
            line => AssertLine(line, "session-revocation-timed-out"));
        Assert.False(Directory.Exists(paths.SettingsDirectory));
        Assert.False(Directory.Exists(paths.DraftDirectory));
    }

    [Fact]
    public void ReportsAnUnwritableLogLocationWithoutEscapingTheBoundary()
    {
        using var scratch = new ScratchDirectory();
        var paths = PathsIn(scratch.Path);
        File.WriteAllText(paths.LogDirectory, "existing user data");

        var diagnostics = new SafeDiagnostics(paths);

        Assert.False(diagnostics.Record(DiagnosticEvent.StartupFailed));
        Assert.Equal("existing user data", File.ReadAllText(paths.LogDirectory));
        Assert.Single(Directory.GetFileSystemEntries(scratch.Path));
    }

    [Fact]
    public void KeepsTheDiagnosticFileBounded()
    {
        using var scratch = new ScratchDirectory();
        var paths = PathsIn(scratch.Path);
        var diagnostics = new SafeDiagnostics(paths);
        Assert.True(diagnostics.Record(DiagnosticEvent.Startup));
        var log = Assert.Single(Directory.GetFiles(paths.LogDirectory));
        using (var file = File.OpenWrite(log))
            file.SetLength(64 * 1024);

        Assert.False(diagnostics.Record(DiagnosticEvent.Shutdown));
        Assert.Equal(64 * 1024, new FileInfo(log).Length);
    }

    private static void AssertLine(string line, string eventCode)
    {
        var fields = line.Split('\t');
        Assert.Equal(2, fields.Length);
        Assert.True(DateTimeOffset.TryParse(fields[0], out var utc));
        Assert.Equal(TimeSpan.Zero, utc.Offset);
        Assert.Equal(eventCode, fields[1]);
    }

    private static AppPaths PathsIn(string root) =>
        new(Path.Combine(root, "settings"), Path.Combine(root, "drafts"), Path.Combine(root, "logs"));
}
