namespace PkgSweep.Core;

/// <param name="HowToClean">A sentence for the user, because pkgsweep doesn't clean this cache itself.</param>
public sealed record OtherCache(string Name, string Folder, string HowToClean);

/// <summary>Finds caches of package managers that pkgsweep only reports.</summary>
public sealed class OtherCaches(Func<string, string?> getEnvironmentVariable, string homeFolder, string localDataFolder)
{
    public static OtherCaches ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return new(
            Environment.GetEnvironmentVariable,
            home,
            OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : string.IsNullOrEmpty(data) ? Path.Combine(home, ".local", "share")
                : data);
    }

    public IReadOnlyList<OtherCache> Find()
    {
        var cacheHome = Variable("XDG_CACHE_HOME") ?? Path.Combine(homeFolder, ".cache");
        var macLibrary = Path.Combine(homeFolder, "Library");
        var goPath = Variable("GOPATH")?.Split(Path.PathSeparator)[0] ?? Path.Combine(homeFolder, "go");
        OtherCache?[] caches =
        [
            Create("Gradle", "Gradle removes files it hasn't used for 30 days itself.",
                Path.Combine(Variable("GRADLE_USER_HOME") ?? Path.Combine(homeFolder, ".gradle"), "caches")),
            Create("Maven", "Maven has no command to clean it. It may contain packages you installed locally.",
                Path.Combine(homeFolder, ".m2", "repository")),
            Create("Go modules", "Run 'go clean -modcache' to empty it.",
                Variable("GOMODCACHE") ?? Path.Combine(goPath, "pkg", "mod")),
            Create("Go builds", "Run 'go clean -cache' to empty it.",
                Variable("GOCACHE"), Path.Combine(localDataFolder, "go-build"), Path.Combine(macLibrary, "Caches", "go-build"), Path.Combine(cacheHome, "go-build")),
            Create("Cargo", "Cargo 1.88 and newer removes old files itself.",
                Path.Combine(Variable("CARGO_HOME") ?? Path.Combine(homeFolder, ".cargo"), "registry")),
            Create("pnpm", "Run 'pnpm store prune' to clean it.",
                Variable("PNPM_HOME") is { } pnpm ? Path.Combine(pnpm, "store") : null, Path.Combine(localDataFolder, "pnpm", "store"), Path.Combine(macLibrary, "pnpm", "store")),
            Create("uv", "Run 'uv cache prune' to clean it.",
                Variable("UV_CACHE_DIR"), Path.Combine(localDataFolder, "uv", "cache"), Path.Combine(cacheHome, "uv")),
        ];
        return [.. caches.OfType<OtherCache>()];
    }

    /// <summary>Uses the first folder that exists.</summary>
    private static OtherCache? Create(string name, string howToClean, params string?[] folders) =>
        folders.FirstOrDefault(Directory.Exists) is { } folder ? new(name, FilePaths.Normalize(folder), howToClean) : null;

    private string? Variable(string name) => getEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
}
