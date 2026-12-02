namespace MyDmsVn.Client.Platform.Tests;

internal sealed class ScratchDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("mydmsvn-platform-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
