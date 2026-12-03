using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MyDmsVn.Client.Platform.Printing;

internal static class PdfOutputFile
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    public static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            CreateWindowsPrivateDirectory(path);
            return;
        }

        var directory = Directory.CreateDirectory(path, PrivateDirectory);
        RejectLink(directory);
        File.SetUnixFileMode(path, PrivateDirectory);
    }

    public static async Task WriteNewAsync(string path, byte[] pdf, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FileStream stream = OperatingSystem.IsWindows()
            ? CreateWindowsPrivateFile(path)
            : new(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Options = FileOptions.Asynchronous,
                UnixCreateMode = PrivateFile
            });

        try
        {
            await using (stream)
            {
                await stream.WriteAsync(pdf, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    public static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [SupportedOSPlatform("windows")]
    private static void CreateWindowsPrivateDirectory(string path)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(CurrentOwner(), FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None,
            AccessControlType.Allow));

        var directory = security.CreateDirectory(path);
        RejectLink(directory);
        // The create extension returns an existing directory without applying the supplied ACL.
        directory.SetAccessControl(security);
    }

    [SupportedOSPlatform("windows")]
    private static FileStream CreateWindowsPrivateFile(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(CurrentOwner(), FileSystemRights.FullControl,
            AccessControlType.Allow));
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096,
            FileOptions.Asynchronous, security);
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier CurrentOwner()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new UnauthorizedAccessException("The current OS user could not be identified.");
    }

    private static void RejectLink(DirectoryInfo directory)
    {
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The PDF preview directory cannot be a link.");
    }
}
