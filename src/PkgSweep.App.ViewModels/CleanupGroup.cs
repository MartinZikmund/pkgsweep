using CommunityToolkit.Mvvm.ComponentModel;
using PkgSweep.Core;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.App.ViewModels;

public enum GroupKind
{
    NotNeeded,
    OldVersions,
    NuGetDownloads,
    NpmDownloads,
    NpmTools,
    Leftovers,
}

/// <summary>One package or tool that can go.</summary>
public sealed record CleanupItem(string Name, string? Version, long Bytes, DateTimeOffset LastUsed, string Folder)
{
    public string SizeText => ByteSize.Format(Bytes);

    public string LastUsedText => LastUsed.ToLocalTime().ToString("d");
}

/// <summary>Things that can go for the same reason, which the user can keep or delete together.</summary>
/// <param name="items">Empty when the single files wouldn't mean anything to the user.</param>
public sealed partial class CleanupGroup(GroupKind kind, string title, string description, long bytes, IReadOnlyList<CleanupItem> items) : ObservableObject
{
    public GroupKind Kind => kind;

    public string Title => title;

    public string Description => description;

    public long Bytes => bytes;

    public string SizeText => ByteSize.Format(bytes);

    public IReadOnlyList<CleanupItem> Items => items;

    public bool HasItems => items.Count > 0;

    /// <summary>Leftovers are already out of the cache, so there's nothing to keep.</summary>
    public bool CanDeselect => kind != GroupKind.Leftovers;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    internal static IReadOnlyList<CleanupGroup> Create(CleanupPlan plan)
    {
        var packages = plan.NuGet.Packages.SelectMany(p => p.Removable).ToLookup(p => p.Reason);
        var downloads = plan.NuGet.HttpCaches.SelectMany(c => c.Stale).ToList();
        var npmFiles = plan.Npm.SelectMany(n => n.Files).ToList();
        var tools = plan.Npm.SelectMany(n => n.Tools).ToList();
        var leftovers = plan.NuGet.Packages.Sum(p => p.LeftoverBytes) + plan.Npm.Sum(n => n.LeftoverBytes);
        CleanupGroup[] groups =
        [
            FromPackages(
                GroupKind.NotNeeded,
                "NuGet packages your projects don't need",
                "No active project needs these versions."),
            FromPackages(
                GroupKind.OldVersions,
                plan.NuGet.KnowsProjects ? "Old versions of other NuGet packages" : "Old NuGet package versions",
                plan.NuGet.KnowsProjects ? "No project mentions these packages. The latest version of each stays." : "The latest version of each package stays."),
            new(GroupKind.NuGetDownloads, "NuGet download cache", $"{Count(downloads.Count, "old file")} that NuGet no longer uses.", downloads.Sum(f => f.Size), []),
            new(GroupKind.NpmDownloads, "npm download cache", $"{Count(npmFiles.Count, "file")} that are old or that npm no longer lists.", npmFiles.Sum(f => f.Size), []),
            new(GroupKind.NpmTools, "npx tools", $"{Count(tools.Count, "tool")} not used in the last 30 days.", tools.Sum(t => t.Size), [.. tools.Select(t => new CleanupItem(Path.GetFileName(t.Path), null, t.Size, t.LastUsed, t.Path))]),
            new(GroupKind.Leftovers, "Left over from an earlier cleanup", "Already out of the cache, but still taking up space.", leftovers, []),
        ];
        return [.. groups.Where(g => g.Bytes > 0).OrderByDescending(g => g.Bytes)];

        CleanupGroup FromPackages(GroupKind kind, string title, string description)
        {
            var items = packages[kind == GroupKind.NotNeeded ? RemovalReason.NotNeeded : RemovalReason.OldVersion]
                .OrderByDescending(p => p.Size)
                .Select(p => new CleanupItem(p.Package.Id, p.Package.Version.ToString(), p.Size, p.Package.LastUsed, p.Package.Path))
                .ToList();
            return new(kind, title, $"{Count(items.Count, "version")}. {description}", items.Sum(i => i.Bytes), items);
        }
    }

    /// <summary>Leaves out everything the user wants to keep.</summary>
    internal static CleanupPlan Select(CleanupPlan plan, IEnumerable<CleanupGroup> groups)
    {
        var selected = groups.Where(g => g.IsSelected).Select(g => g.Kind).ToHashSet();
        return new(
            plan.NuGet with
            {
                Packages = [.. plan.NuGet.Packages.Select(p => p with { Removable = [.. p.Removable.Where(IsSelected)] }).Where(p => p.RemovableBytes > 0)],
                HttpCaches = selected.Contains(GroupKind.NuGetDownloads) ? plan.NuGet.HttpCaches : [],
            },
            [
                .. plan.Npm.Select(n => n with
                {
                    Files = selected.Contains(GroupKind.NpmDownloads) ? n.Files : [],
                    Tools = selected.Contains(GroupKind.NpmTools) ? n.Tools : [],
                }).Where(n => n.RemovableBytes > 0),
            ]);

        bool IsSelected(RemovablePackage package) =>
            selected.Contains(package.Reason == RemovalReason.NotNeeded ? GroupKind.NotNeeded : GroupKind.OldVersions);
    }

    internal static string Count(int count, string noun) => $"{count:N0} {noun}{(count == 1 ? "" : "s")}";
}
