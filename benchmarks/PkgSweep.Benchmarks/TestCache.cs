namespace PkgSweep.Benchmarks;

/// <summary>A cache where every package has one version in use and nine that weren't used for a year.</summary>
internal static class TestCache
{
    public const int PackageCount = 500;
    public const int VersionsPerPackage = 10;
    public const int FilesPerVersion = 40;

    public static void Create(string root, int packageCount = PackageCount, int fileSize = 4096)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        var content = new byte[fileSize];
        var old = DateTime.UtcNow.AddDays(-365);
        Parallel.For(0, packageCount * VersionsPerPackage, new() { MaxDegreeOfParallelism = 8 }, i =>
        {
            var version = (i % VersionsPerPackage) + 1;
            var library = Directory.CreateDirectory(Path.Combine(root, $"package{i / VersionsPerPackage}", $"{version}.0.0", "lib"));
            Write(Path.Combine(library.Parent!.FullName, ".nupkg.metadata"), """{ "version": 2, "contentHash": "abc==", "source": "https://api.nuget.org/v3/index.json" }"""u8);
            for (var file = 1; file < FilesPerVersion; file++)
            {
                Write(Path.Combine(library.FullName, $"file{file}.dll"), content);
            }

            void Write(string path, ReadOnlySpan<byte> bytes)
            {
                File.WriteAllBytes(path, bytes);
                if (version < VersionsPerPackage)
                {
                    File.SetLastWriteTimeUtc(path, old);
                    File.SetLastAccessTimeUtc(path, old);
                }
            }
        });
    }

    public static int CountVersions(string root) => Directory.GetDirectories(root)
        .Where(package => Path.GetFileName(package).StartsWith("package", StringComparison.Ordinal))
        .Sum(package => Directory.GetDirectories(package).Length);
}
