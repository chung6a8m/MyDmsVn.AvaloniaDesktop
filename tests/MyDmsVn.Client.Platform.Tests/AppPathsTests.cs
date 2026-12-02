using MyDmsVn.Client.Platform;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void CurrentUserPathsAreAbsoluteDistinctAndOutsideTheInstallDirectory()
    {
        var paths = AppPaths.ForCurrentUser();
        string[] directories = [paths.SettingsDirectory, paths.DraftDirectory, paths.LogDirectory];

        Assert.Equal(3, directories.Distinct(StringComparer.Ordinal).Count());
        Assert.All(directories, path =>
        {
            Assert.True(Path.IsPathFullyQualified(path));
            var relative = Path.GetRelativePath(AppContext.BaseDirectory, path);
            Assert.True(Path.IsPathFullyQualified(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar),
                "User data must be outside the application binary directory.");
        });
    }

    [Fact]
    public void LinuxUsesAbsoluteXdgRootsAndRejectsRelativeRootsWithoutWriting()
    {
        using var scratch = new ScratchDirectory();
        var home = Path.Combine(scratch.Path, "home");
        var state = Path.Combine(scratch.Path, "state");
        var paths = AppPaths.ForLinux(home, "relative-config", null, state);

        Assert.Equal(Path.Combine(home, ".config", "MyDmsVn", "settings"), paths.SettingsDirectory);
        Assert.Equal(Path.Combine(home, ".local", "share", "MyDmsVn", "drafts"), paths.DraftDirectory);
        Assert.Equal(Path.Combine(state, "MyDmsVn", "logs"), paths.LogDirectory);
        Assert.Empty(Directory.GetFileSystemEntries(scratch.Path));
    }

    [Fact]
    public void MissingHomeCannotFallbackToTheWorkingDirectory()
    {
        Assert.Throws<InvalidOperationException>(() => AppPaths.ForLinux("", "relative", null, null));
    }
}
