namespace PkgSweep.Core;

public sealed record CachedFile(string Path, long Size, DateTimeOffset LastWrite)
{
    internal static CachedFile From(FileInfo file) => new(file.FullName, file.Length, file.LastWriteTimeUtc);
}
