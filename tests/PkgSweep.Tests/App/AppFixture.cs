using PkgSweep.App.ViewModels;
using PkgSweep.Core;
using PkgSweep.Core.Projects;
using PkgSweep.Tests.Npm;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.App;

/// <summary>An app whose caches and settings all live in a temporary folder.</summary>
internal sealed class AppFixture : IDisposable
{
    public static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime Old = Now.AddDays(-100);

    private readonly TempFolder _root = new();

    public AppFixture()
    {
        Projects = new(Path.Combine(_root.Path, "projects.json"));
        LockFile = Path.Combine(_root.Path, "cleanup.lock");
        Npm = new(Path.Combine(_root.Path, "npm"));
    }

    public ProjectStore Projects { get; }

    public string LockFile { get; }

    public NpmFiles Npm { get; }

    public MutableTime Time { get; } = new() { Now = new(Now) };

    public List<string> SuggestedRoots { get; } = [];

    public string Packages => Path.Combine(_root.Path, "home", ".nuget", "packages");

    public string HttpCache => Path.Combine(_root.Path, "data", "NuGet", "v3-cache");

    public void Dispose() => _root.Dispose();

    public AppServices CreateServices() => new(
        new(
            new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, "NuGet.Config"), Path.Combine(_root.Path, "data")),
            new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, ".npmrc"), null, Npm.Folder),
            Projects,
            Time,
            _ => true),
        new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, "data")),
        Projects,
        LockFile,
        Time,
        _ => true,
        () => SuggestedRoots);

    public string WritePackage(string id, string version) => PackageFiles.Write(Packages, id, version, accessed: Old, written: Old);

    public string CreateFolder(string name) => Directory.CreateDirectory(Path.Combine(_root.Path, name)).FullName;

    public void WriteOldDownload(int size)
    {
        Directory.CreateDirectory(HttpCache);
        var file = Path.Combine(HttpCache, "list_moq.dat");
        File.WriteAllBytes(file, new byte[size]);
        File.SetLastWriteTimeUtc(file, Old);
    }

    public sealed class MutableTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
