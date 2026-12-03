using System.ComponentModel;
using MyDmsVn.Client.Platform.Printing;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class PdfOutputTests
{
    private static readonly byte[] Pdf = "%PDF-test\n"u8.ToArray();

    [Fact]
    public async Task ExportPublishesOnlyInsideGuardAndReplacesDestination()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "Bản xem trước.pdf");
        await File.WriteAllTextAsync(path, "previous", TestContext.Current.CancellationToken);
        var destination = PdfFileExporter.CaptureDestination(path);

        int checks = 0;
        bool saved = await PdfFileExporter.SaveAsync(destination, Pdf, publish =>
        {
            Assert.Equal("previous", File.ReadAllText(path));
            if (++checks == 1)
            {
                Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
                publish();
            }
            else
            {
                publish();
                Assert.Equal(Pdf, File.ReadAllBytes(path));
            }
            return true;
        }, TestContext.Current.CancellationToken);

        Assert.True(saved);
        Assert.Equal(2, checks);
        Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task DeniedExportNeverStagesPlaintextInDestination()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "existing.pdf");
        await File.WriteAllTextAsync(path, "previous", TestContext.Current.CancellationToken);
        var destination = PdfFileExporter.CaptureDestination(path);

        bool saved = await PdfFileExporter.SaveAsync(destination, Pdf, _ =>
        {
            Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
            Assert.Equal("previous", File.ReadAllText(path));
            return false;
        }, TestContext.Current.CancellationToken);

        Assert.False(saved);
        Assert.Equal("previous", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task DeniedPublicationAfterAdmittedStagingKeepsOriginal()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "existing.pdf");
        var cancellation = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(path, "previous", cancellation);
        var destination = PdfFileExporter.CaptureDestination(path);
        int checks = 0;

        bool saved = await PdfFileExporter.SaveAsync(destination, Pdf, publish =>
        {
            Assert.Equal("previous", File.ReadAllText(path));
            if (++checks == 1)
            {
                publish();
                return true;
            }
            string staging = Assert.Single(Directory.GetFiles(scratch.Path, "*.tmp"));
            Assert.Equal(Pdf, File.ReadAllBytes(staging));
            return false;
        }, cancellation);

        Assert.False(saved);
        Assert.Equal(2, checks);
        Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
        Assert.Equal("previous", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CancelledExportAtHandoffLeavesNoFile(int cancelAt)
    {
        using var scratch = new ScratchDirectory();
        using var cancellation = new CancellationTokenSource();
        string path = Path.Combine(scratch.Path, "cancelled.pdf");
        var destination = PdfFileExporter.CaptureDestination(path);

        int checks = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PdfFileExporter.SaveAsync(destination, Pdf, publish =>
        {
            if (++checks == cancelAt) cancellation.Cancel();
            publish();
            return true;
        }, cancellation.Token));

        Assert.Equal(cancelAt, checks);
        Assert.Empty(Directory.GetFiles(scratch.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DestinationChangedDuringPreparationIsPreserved(bool existed)
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "another-edit.pdf");
        var cancellation = TestContext.Current.CancellationToken;
        if (existed) await File.WriteAllTextAsync(path, "original", cancellation);
        var destination = PdfFileExporter.CaptureDestination(path);

        await File.WriteAllTextAsync(path, "other application wrote this", cancellation);

        await Assert.ThrowsAnyAsync<IOException>(() =>
            PdfFileExporter.SaveAsync(destination, Pdf, Release, cancellation));
        Assert.Equal("other application wrote this", await File.ReadAllTextAsync(path, cancellation));
        Assert.Equal(new[] { path }, Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task PreviewRetainsPrivateFileForViewerAndPrunesExpiredPreviews()
    {
        using var scratch = new ScratchDirectory();
        string? openedPath = null;
        var launcher = CreateLauncher(scratch, path =>
        {
            Assert.Equal(Pdf, File.ReadAllBytes(path));
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            openedPath = path;
            return null;
        });

        Assert.True(await launcher.OpenAsync(Pdf, Release, TestContext.Current.CancellationToken));
        string firstPath = Assert.IsType<string>(openedPath);
        File.SetLastWriteTimeUtc(firstPath, DateTime.UtcNow.AddDays(-2));
        string unrelated = Path.Combine(Path.GetDirectoryName(firstPath)!, "user.pdf");
        await File.WriteAllBytesAsync(unrelated, Pdf, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddDays(-2));

        Assert.True(await launcher.OpenAsync(Pdf, Release, TestContext.Current.CancellationToken));

        Assert.False(File.Exists(firstPath));
        Assert.True(File.Exists(unrelated));
        Assert.True(File.Exists(openedPath));
    }

    [Fact]
    public async Task RejectedPreviewNeverCallsViewerAndRemovesStagingFile()
    {
        using var scratch = new ScratchDirectory();
        var launcher = CreateLauncher(scratch, _ => throw new InvalidOperationException("Viewer called after denial."));

        Assert.False(await launcher.OpenAsync(Pdf, _ => false, TestContext.Current.CancellationToken));

        Assert.Empty(Directory.EnumerateFiles(scratch.Path, "*.pdf", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task MissingViewerReportsFailureAndRemovesStagingFile()
    {
        using var scratch = new ScratchDirectory();
        var launcher = CreateLauncher(scratch, _ => throw new Win32Exception(2));

        Assert.False(await launcher.OpenAsync(Pdf, Release, TestContext.Current.CancellationToken));

        Assert.Empty(Directory.EnumerateFiles(scratch.Path, "*.pdf", SearchOption.AllDirectories));
    }

    private static PdfPreviewLauncher CreateLauncher(ScratchDirectory scratch, Func<string, System.Diagnostics.Process?> launch)
    {
        string PathInsideScratch(string name) => Path.Combine(scratch.Path, name);
        return new(new AppPaths(PathInsideScratch("settings"), PathInsideScratch("drafts"), PathInsideScratch("logs")), launch);
    }

    private static bool Release(Action action)
    {
        action();
        return true;
    }
}
