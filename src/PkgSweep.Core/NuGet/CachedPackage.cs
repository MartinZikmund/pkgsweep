using NuGet.Versioning;

namespace PkgSweep.Core.NuGet;

public enum PackageProtection
{
    None,
    LocalSource,
    UnknownSource,
}

public sealed record CachedPackage(
    string Id,
    NuGetVersion Version,
    string Path,
    DateTimeOffset LastUsed,
    PackageProtection Protection)
{
    /// <summary>Whether the package may not be downloadable again.</summary>
    public bool IsProtected => Protection != PackageProtection.None;
}
