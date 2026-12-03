using System.ComponentModel;
using System.Diagnostics;

namespace MyDmsVn.Client.Platform.Printing;

public sealed class PdfPreviewLauncher
{
    private const string PreviewPrefix = "preview-";
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private static readonly TimeSpan LaunchObservation = TimeSpan.FromSeconds(2);
    private readonly string previewDirectory;
    private readonly Func<string, Process?> launch;

    public PdfPreviewLauncher(AppPaths paths) : this(paths, LaunchViewer) { }

    internal PdfPreviewLauncher(AppPaths paths, Func<string, Process?> launch)
    {
        // On Linux and macOS the pending path already follows the effective OS owner's home.
        // Keep viewer files in a separate directory beside the journal, never in the journal itself.
        string userData = Path.GetDirectoryName(paths.PendingOperationsDirectory)
            ?? throw new ArgumentException("PDF previews require a per-user data directory.", nameof(paths));
        previewDirectory = Path.Combine(userData, "pdf-previews");
        this.launch = launch;
    }

    public async Task<bool> OpenAsync(byte[] pdf, Func<Action, bool> tryRelease, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PdfOutputFile.CreatePrivateDirectory(previewDirectory);
        PruneExpiredFiles();

        string path = Path.Combine(previewDirectory, $"{PreviewPrefix}{Guid.NewGuid():N}.pdf");
        await PdfOutputFile.WriteNewAsync(path, pdf, cancellationToken).ConfigureAwait(false);

        bool handedOff = false;
        Process? viewer = null;
        try
        {
            if (!tryRelease(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                viewer = launch(path);
            }))
                return false;

            handedOff = viewer is null || await ProcessAcceptedAsync(viewer).ConfigureAwait(false);
            return handedOff;
        }
        catch (Win32Exception)
        {
            return false;
        }
        finally
        {
            viewer?.Dispose();
            if (!handedOff) PdfOutputFile.TryDelete(path);
        }
    }

    private void PruneExpiredFiles()
    {
        DateTime cutoff = DateTime.UtcNow - Retention;
        foreach (FileInfo file in new DirectoryInfo(previewDirectory).EnumerateFiles($"{PreviewPrefix}*.pdf"))
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            if (!file.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                Guid.TryParseExact(name.AsSpan(PreviewPrefix.Length), "N", out _) && file.LastWriteTimeUtc < cutoff)
                PdfOutputFile.TryDelete(file.FullName);
        }
    }

    private static Process? LaunchViewer(string path)
    {
        if (OperatingSystem.IsWindows())
            return Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });

        var start = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(path);
        var viewer = new Process { StartInfo = start };
        viewer.OutputDataReceived += static (_, _) => { };
        viewer.ErrorDataReceived += static (_, _) => { };
        try
        {
            if (!viewer.Start()) throw new Win32Exception("The system PDF launcher did not start.");
            viewer.BeginOutputReadLine();
            viewer.BeginErrorReadLine();
            return viewer;
        }
        catch
        {
            viewer.Dispose();
            throw;
        }
    }

    private static async Task<bool> ProcessAcceptedAsync(Process viewer)
    {
        using var deadline = new CancellationTokenSource(LaunchObservation);
        try
        {
            await viewer.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            return viewer.ExitCode == 0;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // Some launchers stay alive with the viewer. File ownership was handed off at Start.
            return true;
        }
    }
}
