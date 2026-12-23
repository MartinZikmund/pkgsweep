namespace PkgSweep.Core.Projects;

/// <summary>A package version, written the way NuGet names its folders.</summary>
public readonly record struct PackageKey
{
    public PackageKey(string id, string version)
    {
        Id = id.ToLowerInvariant();
        Version = version.ToLowerInvariant();
    }

    public string Id { get; }

    public string Version { get; }
}

/// <param name="IsReadable">False when the project's packages couldn't be determined.</param>
public sealed record ProjectInfo(string ObjFolder, DateTimeOffset LastActive, IReadOnlySet<PackageKey> Packages, bool IsReadable = true);
