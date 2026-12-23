using System.Collections.Concurrent;
using System.Text.Json;
using NuGet.Versioning;

namespace PkgSweep.Core.NuGet;

public static class GlobalPackagesFolder
{
    private const string MetadataFileName = ".nupkg.metadata";

    private static readonly EnumerationOptions SkipLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint };

    public static IReadOnlyList<CachedPackage> Scan(string root, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        ConcurrentBag<CachedPackage> packages = [];
        ParallelOptions options = new() { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Environment.ProcessorCount };

        Parallel.ForEach(new DirectoryInfo(root).EnumerateDirectories("*", SkipLinks), options, idFolder =>
        {
            if (idFolder.Name.StartsWith('.'))
            {
                return;
            }

            foreach (var versionFolder in idFolder.EnumerateDirectories("*", SkipLinks))
            {
                if (NuGetVersion.TryParse(versionFolder.Name, out var version))
                {
                    packages.Add(Read(idFolder.Name, version, versionFolder));
                }
            }
        });

        return [.. packages];
    }

    internal static DateTimeOffset GetLastUsed(DirectoryInfo folder)
    {
        FileInfo metadata = new(Path.Combine(folder.FullName, MetadataFileName));
        FileSystemInfo timestamps = metadata.Exists ? metadata : folder;
        return new(timestamps.LastAccessTimeUtc > timestamps.LastWriteTimeUtc ? timestamps.LastAccessTimeUtc : timestamps.LastWriteTimeUtc);
    }

    private static CachedPackage Read(string id, NuGetVersion version, DirectoryInfo folder)
    {
        FileInfo metadata = new(Path.Combine(folder.FullName, MetadataFileName));
        var lastUsed = GetLastUsed(folder);
        if (!metadata.Exists)
        {
            return new(id, version, folder.FullName, lastUsed, PackageProtection.UnknownSource);
        }

        var accessed = metadata.LastAccessTimeUtc;
        var protection = GetProtection(metadata);
        RestoreAccessTime(metadata, accessed);
        return new(id, version, folder.FullName, lastUsed, protection);
    }

    private static PackageProtection GetProtection(FileInfo metadata)
    {
        var source = ReadSource(metadata);
        if (string.IsNullOrEmpty(source))
        {
            return PackageProtection.UnknownSource;
        }

        var isWeb = source.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || source.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        return isWeb ? PackageProtection.None : PackageProtection.LocalSource;
    }

    private static string? ReadSource(FileInfo metadata)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(metadata.FullName));
            return document.RootElement.TryGetProperty("source", out var source) ? source.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // Reading the file counts as a use, which would make every scanned package look recently used.
    private static void RestoreAccessTime(FileInfo metadata, DateTime accessed)
    {
        try
        {
            File.SetLastAccessTimeUtc(metadata.FullName, accessed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A package that looks used is kept, so this is safe to ignore.
        }
    }
}
