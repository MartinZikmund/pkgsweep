namespace PkgSweep.Tests;

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("pkgsweep-test-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
