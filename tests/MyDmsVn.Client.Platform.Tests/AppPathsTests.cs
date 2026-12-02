using MyDmsVn.Client.Platform;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void CurrentUserPathsAreAbsoluteDistinctAndOutsideTheInstallDirectory()
    {
        var paths = AppPaths.ForCurrentUser();
        string[] directories = [paths.SettingsDirectory, paths.DraftDirectory, paths.LogDirectory, paths.PendingOperationsDirectory];

        Assert.Equal(4, directories.Distinct(StringComparer.Ordinal).Count());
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
    public void PendingPathUsesOwnerHomeAcrossProfileEnvironmentOverrides()
    {
        using var scratch = new ScratchDirectory();
        var owner = Path.Combine(scratch.Path, "owner");
        var first = AppPaths.ForLinux(owner, null, null, null, owner);
        var second = AppPaths.ForLinux(Path.Combine(scratch.Path, "alternate-home"), null,
            Path.Combine(scratch.Path, "alternate-data"), Path.Combine(scratch.Path, "alternate-state"), owner);
        Assert.Equal(first.PendingOperationsDirectory, second.PendingOperationsDirectory);
        Assert.NotEqual(first.DraftDirectory, second.DraftDirectory);
    }

    [Fact]
    public void MissingHomeCannotFallbackToTheWorkingDirectory()
    {
        Assert.Throws<InvalidOperationException>(() => AppPaths.ForLinux("", "relative", null, null));
    }
}
