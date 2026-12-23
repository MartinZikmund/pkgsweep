using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PkgSweep.Core.Npm;

/// <summary>Reads npm's download cache, which npm keeps in the format of its cacache library.</summary>
/// <remarks>
/// Each index file holds one entry per line, and the last line of a key wins. Entries point to content files named after their hash.
/// </remarks>
internal static class NpmCacheIndex
{
    private const string IndexFolder = "index-v5";
    private const string ContentFolder = "content-v2";
    private const string TemporaryFolder = "tmp";

    /// <summary>npm writes content before the entry that points to it, so new files may still be in use.</summary>
    private static readonly TimeSpan KeepUnlistedFor = TimeSpan.FromHours(24);

    private static readonly EnumerationOptions AllFiles = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
    private static readonly EnumerationOptions WithoutLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint };

    /// <summary>Returns null when the cache isn't in the format we know.</summary>
    public static IReadOnlyList<CachedFile>? FindRemovable(string cache, DateTimeOffset now, TimeSpan keepFor, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(cache))
        {
            return [];
        }

        if (Directory.GetDirectories(cache).Select(Path.GetFileName).Any(name => name is not (IndexFolder or ContentFolder or TemporaryFolder)))
        {
            return null;
        }

        ConcurrentBag<CachedFile> removable = [];
        ConcurrentDictionary<string, byte> needed = new(FilePaths.Comparer);
        var content = Path.Combine(cache, ContentFolder);
        try
        {
            DiskWork.ForEach(GetFolders(Path.Combine(cache, IndexFolder)), folder =>
            {
                foreach (var file in folder.EnumerateFiles("*", AllFiles))
                {
                    var entries = ReadEntries(file.FullName);
                    if (entries.All(e => now - e.Time > keepFor))
                    {
                        removable.Add(CachedFile.From(file));
                        continue;
                    }

                    foreach (var path in entries.SelectMany(e => GetContentPaths(content, e.Integrity)))
                    {
                        needed[path] = 0;
                    }
                }
            }, cancellationToken);
        }
        catch (AggregateException e) when (e.InnerExceptions.All(i => i is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException or KeyNotFoundException))
        {
            // Without the whole index, there is no telling which content is still needed.
            return null;
        }

        var unlisted = GetFolders(content).SelectMany(algorithm => algorithm.GetDirectories("*", WithoutLinks))
            .Concat(new[] { new DirectoryInfo(Path.Combine(cache, TemporaryFolder)) }.Where(f => f.Exists));
        DiskWork.ForEach(unlisted, folder =>
        {
            foreach (var file in folder.EnumerateFiles("*", AllFiles))
            {
                if (!needed.ContainsKey(file.FullName) && now - file.LastWriteTimeUtc > KeepUnlistedFor)
                {
                    removable.Add(CachedFile.From(file));
                }
            }
        }, cancellationToken);
        return [.. removable];
    }

    private static DirectoryInfo[] GetFolders(string folder) => Directory.Exists(folder) ? new DirectoryInfo(folder).GetDirectories("*", WithoutLinks) : [];

    private static List<Entry> ReadEntries(string file)
    {
        Dictionary<string, Entry?> entries = [];
        foreach (var line in File.ReadLines(file))
        {
            // npm ignores lines whose hash doesn't match, such as half-written ones.
            if (line.Split('\t', 2) is not [var hash, var text] || hash != Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(text))))
            {
                continue;
            }

            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            var integrity = root.TryGetProperty("integrity", out var value) ? value.GetString() : null;

            // An entry without a hash means the key was deleted.
            entries[root.GetProperty("key").GetString()!] = integrity is null ? null : new(integrity, DateTimeOffset.FromUnixTimeMilliseconds(root.GetProperty("time").GetInt64()));
        }

        return [.. entries.Values.OfType<Entry>()];
    }

    private static IEnumerable<string> GetContentPaths(string content, string integrity)
    {
        foreach (var hash in integrity.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // <algorithm>-<base64>?<options>
            var parts = hash.Split('?')[0].Split('-', 2);
            var hex = Convert.ToHexStringLower(Convert.FromBase64String(parts[1]));
            yield return Path.Combine(content, parts[0], hex[..2], hex[2..4], hex[4..]);
        }
    }

    private sealed record Entry(string Integrity, DateTimeOffset Time);
}
