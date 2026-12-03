namespace MyDmsVn.Client.Platform.Printing;

public static class PdfFileExporter
{
    public static PdfExportDestination CaptureDestination(string path) => new(path);

    public static async Task<bool> SaveAsync(PdfExportDestination destination, byte[] pdf, Func<Action, bool> tryRelease,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Admitting the destination write is itself a handoff: a sync client or
        // share can observe the staging file. Do I/O after leaving the session lock.
        if (!tryRelease(static () => { }))
            return false;

        string stagingPath = Path.Combine(destination.Directory, $".mydmsvn-pdf-{Guid.NewGuid():N}.tmp");
        await PdfOutputFile.WriteNewAsync(stagingPath, pdf, cancellationToken).ConfigureAwait(false);

        try
        {
            return tryRelease(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                destination.Publish(stagingPath);
            });
        }
        finally
        {
            PdfOutputFile.TryDelete(stagingPath);
        }
    }
}

public sealed class PdfExportDestination
{
    private readonly string path;
    private readonly FileState? original;

    internal PdfExportDestination(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.EndsInDirectorySeparator(path))
            throw new ArgumentException("The PDF destination must be an absolute local file path.", nameof(path));

        this.path = Path.GetFullPath(path);
        Directory = Path.GetDirectoryName(this.path)
            ?? throw new ArgumentException("The PDF destination must be a file path.", nameof(path));
        original = ReadFileState();
    }

    internal string Directory { get; }

    internal void Publish(string stagingPath)
    {
        if (original is not null && original != ReadFileState())
            throw new IOException("The PDF destination changed while the preview was being prepared.");

        // A path selected while absent gets an atomic no-overwrite move. A previously existing
        // file gets an atomic replacement after revalidation; the filesystem offers no portable compare-and-replace.
        File.Move(stagingPath, path, overwrite: original is not null);
    }

    private FileState? ReadFileState()
    {
        var file = new FileInfo(path);
        if (!file.Exists) return null;
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The PDF destination cannot be a link.");

        return new(file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc, file.Attributes);
    }

    private sealed record FileState(long Length, DateTime CreatedAt, DateTime UpdatedAt, FileAttributes Attributes);
}
