namespace MyDmsVn.Client.Platform;

public sealed record AppPaths(string SettingsDirectory, string DraftDirectory, string LogDirectory)
{
    private const string AppFolder = "MyDmsVn";

    public string PendingOperationsDirectory { get; init; } =
        Path.Combine(Path.GetDirectoryName(DraftDirectory) ?? string.Empty, "pending");

    public static AppPaths ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify);

        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            var root = Path.Combine(AbsolutePath(local) ?? Path.Combine(RequireHome(home), "AppData", "Local"), AppFolder);
            return new(Path.Combine(root, "settings"), Path.Combine(root, "drafts"), Path.Combine(root, "logs"));
        }

        if (OperatingSystem.IsMacOS())
        {
            var library = Path.Combine(RequireHome(home), "Library");
            var ownerLibrary = Path.Combine(RequireHome(UnixAccountHome.Read()), "Library");
            var root = Path.Combine(library, "Application Support", AppFolder);
            return new(Path.Combine(root, "settings"), Path.Combine(root, "drafts"),
                Path.Combine(library, "Logs", AppFolder))
            {
                PendingOperationsDirectory = Path.Combine(ownerLibrary, "Application Support", AppFolder, "pending")
            };
        }

        if (OperatingSystem.IsLinux())
        {
            return ForLinux(home, Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
                Environment.GetEnvironmentVariable("XDG_DATA_HOME"),
                Environment.GetEnvironmentVariable("XDG_STATE_HOME"), UnixAccountHome.Read());
        }

        throw new PlatformNotSupportedException("No per-user application path is defined for this OS.");
    }

    internal static AppPaths ForLinux(string home, string? configHome, string? dataHome, string? stateHome,
        string? ownerHome = null)
    {
        var config = AbsolutePath(configHome) ?? Path.Combine(RequireHome(home), ".config");
        var data = AbsolutePath(dataHome) ?? Path.Combine(RequireHome(home), ".local", "share");
        var state = AbsolutePath(stateHome) ?? Path.Combine(RequireHome(home), ".local", "state");
        return new(Path.Combine(config, AppFolder, "settings"), Path.Combine(data, AppFolder, "drafts"),
            Path.Combine(state, AppFolder, "logs"))
        {
            PendingOperationsDirectory = Path.Combine(RequireHome(ownerHome ?? home), ".local", "share", AppFolder, "pending")
        };
    }

    private static string? AbsolutePath(string? value) =>
        !string.IsNullOrEmpty(value) && Path.IsPathFullyQualified(value) ? Path.GetFullPath(value) : null;

    private static string RequireHome(string home) =>
        AbsolutePath(home) ?? throw new InvalidOperationException("The current user has no absolute home directory.");
}
