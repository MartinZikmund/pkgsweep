namespace PkgSweep.Tests.NuGet;

/// <summary>Writes packages the way NuGet lays them out on disk.</summary>
internal static class PackageFiles
{
    public const string NuGetOrg = "https://api.nuget.org/v3/index.json";

    public static string Write(string root, string id, string version, string? source = NuGetOrg, DateTime? accessed = null, DateTime? written = null)
    {
        var folder = Path.Combine(root, id, version);
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        File.WriteAllText(Path.Combine(folder, "lib", $"{id}.dll"), "content");
        var sourceProperty = source is null ? "" : $", \"source\": \"{source.Replace("\\", "\\\\")}\"";
        var metadata = Path.Combine(folder, ".nupkg.metadata");
        File.WriteAllText(metadata, $"{{ \"version\": 2, \"contentHash\": \"abc==\"{sourceProperty} }}");
        File.SetLastWriteTimeUtc(metadata, written ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastAccessTimeUtc(metadata, accessed ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return folder;
    }
}
