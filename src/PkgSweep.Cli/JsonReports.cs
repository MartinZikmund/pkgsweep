using System.Text.Json;
using System.Text.Json.Serialization;

namespace PkgSweep.Cli;

/// <param name="WorthCleaning">Whether at least 1 GB can go.</param>
internal sealed record StatusReport(int Version, bool WorthCleaning, long RemovableBytes, bool KnowsProjects, IReadOnlyList<CacheReport> Caches);

/// <param name="RequestedBytes">The value of --free.</param>
/// <param name="KnowsProjects">Null when NuGet isn't cleaned, because only NuGet's rules depend on projects.</param>
internal sealed record CleanReport(int Version, bool Deleted, long RemovableBytes, long FreedBytes, int SkippedItems, long? RequestedBytes, bool? KnowsProjects, IReadOnlyList<CacheReport> Caches);

/// <param name="SuggestedRoots">Folders that probably hold projects, when there are no roots yet.</param>
internal sealed record RootsReport(int Version, IReadOnlyList<string> Roots, int Projects, int ActiveProjects, DateTimeOffset? LastSearch, IReadOnlyList<string>? SuggestedRoots);

/// <param name="Active">Whether the system will really run the cleanup.</param>
internal sealed record ScheduleReport(int Version, bool Active, string? Frequency, long? WhenFreeBelowBytes, string Scheduler, string LogFile);

/// <param name="RemovableBytes">Null for caches that pkgsweep doesn't clean.</param>
/// <param name="ProtectedItems">Packages that always stay because they may not be downloadable again.</param>
/// <param name="LeftoverBytes">What an interrupted cleanup left behind. Included in RemovableBytes, but not in RemovableItems.</param>
/// <param name="AccessTimesRecorded">When false, "last used" means "installed".</param>
/// <param name="Items">The largest items. RemovableItems is the full count.</param>
internal sealed record CacheReport(
    string Name,
    string Folder,
    long? SizeBytes = null,
    long? RemovableBytes = null,
    int? RemovableItems = null,
    int? ProtectedItems = null,
    long? LeftoverBytes = null,
    bool? AccessTimesRecorded = null,
    string? HowToClean = null,
    IReadOnlyList<ItemReport>? Items = null);

/// <param name="Protected">True for packages that may not be downloadable again. They're only here with --include-protected.</param>
internal sealed record ItemReport(string Name, string? Version, long SizeBytes, DateTimeOffset LastUsed, string Reason, bool? Protected = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StatusReport))]
[JsonSerializable(typeof(CleanReport))]
[JsonSerializable(typeof(RootsReport))]
[JsonSerializable(typeof(ScheduleReport))]
internal sealed partial class JsonReports : JsonSerializerContext
{
    /// <summary>Goes up when a change could break a script that reads the output.</summary>
    public const int FormatVersion = 1;
}
