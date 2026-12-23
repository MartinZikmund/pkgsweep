using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.Cli;

/// <summary>Everything the commands need from the outside world.</summary>
/// <param name="LockFile">Held while deleting, so only one cleanup runs at a time.</param>
/// <param name="SuggestRoots">Finds folders that probably hold the user's projects.</param>
/// <param name="AskUser">Reads an answer, or null when nobody is there to answer.</param>
/// <param name="SetColor">Changes the text color, where null is the normal one. Missing when there is no terminal, or it's too narrow for the logo.</param>
public sealed record CliContext(
    NuGetLocations Locations,
    NpmLocations Npm,
    OtherCaches Others,
    ProjectStore Projects,
    string LockFile,
    TimeProvider Time,
    TextWriter Output,
    TextWriter Error,
    Func<string?>? AskUser,
    Func<string, bool> AreAccessTimesRecorded,
    Func<IReadOnlyList<string>> SuggestRoots,
    ScheduleContext Schedule,
    Action<ConsoleColor?>? SetColor = null);

public static class ExitCode
{
    public const int Success = 0;
    public const int Failed = 1;
    public const int WrongArguments = 2;
    public const int Incomplete = 3;
}

public static class CliApp
{
    private const int DefaultDays = 30;
    private const int PreviewLength = 20;
    private const long WorthCleaningBytes = 1L << 30;
    private const string HowToAddRoots = "pkgsweep doesn't know your projects, so it keeps the latest versions. Run 'pkgsweep roots add <folder>' to keep what they need instead.";
    private static readonly TimeSpan SearchInterval = TimeSpan.FromDays(7);

    /// <summary>Long enough to look at a preview and then delete without searching twice.</summary>
    private static readonly TimeSpan SearchIntervalWithoutAccessTimes = TimeSpan.FromMinutes(10);

    private static readonly string[] Cleanable = ["nuget", "npm"];

    public static int Run(string[] args, CliContext context)
    {
        if (args.Length == 0 && context.SetColor is not null)
        {
            Logo.Write(context.Output, context.SetColor);
        }

        var parseResult = CreateRootCommand(context).Parse(args.Length == 0 ? ["--help"] : args);
        if (parseResult.Errors.Count > 0)
        {
            foreach (var error in parseResult.Errors)
            {
                context.Error.WriteLine(error.Message);
            }

            context.Error.WriteLine("Run 'pkgsweep --help' for usage.");
            return ExitCode.WrongArguments;
        }

        try
        {
            return parseResult.Invoke(new() { Output = context.Output, Error = context.Error, EnableDefaultExceptionHandler = false });
        }
        catch (Exception e) when (IsExpected(e))
        {
            context.Error.WriteLine(e.Message);
            return ExitCode.Failed;
        }
    }

    /// <summary>Whether the message alone tells the user what went wrong.</summary>
    internal static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException;

    internal static Option<string> CreateSizeOption(string name, string description)
    {
        Option<string> option = new(name) { Description = description };
        option.Validators.Add(result =>
        {
            if (result.Tokens is [var token] && !ByteSize.TryParse(token.Value, out _))
            {
                result.AddError($"{name} doesn't understand '{token.Value}'. Use a size like 500MB or 20GB.");
            }
        });
        return option;
    }

    internal static long? GetSize(ParseResult result, Option<string> option) => ByteSize.TryParse(result.GetValue(option), out var bytes) ? bytes : null;

    private static RootCommand CreateRootCommand(CliContext context)
    {
        Option<int> days = new("--days")
        {
            Description = "Count projects and packages as used if that was in the last N days.",
            DefaultValueFactory = _ => DefaultDays,
        };
        days.Validators.Add(result =>
        {
            if (result.Tokens is [var token] && int.TryParse(token.Value, out var value) && value < 1)
            {
                result.AddError("--days must be at least 1.");
            }
        });
        Option<bool> yes = new("--yes", "-y") { Description = "Delete without asking." };
        Option<bool> all = new("--all") { Description = $"List every package, not just the {PreviewLength} largest." };

        Option<string> only = new("--only") { Description = $"Clean only some caches, separated by commas: {string.Join(", ", Cleanable)}." };
        only.Validators.Add(result =>
        {
            foreach (var unknown in SplitNames(result.Tokens is [var token] ? token.Value : null).Except(Cleanable))
            {
                result.AddError($"--only doesn't know '{unknown}'. It knows {string.Join(" and ", Cleanable)}.");
            }
        });

        var free = CreateSizeOption("--free", "Stop once this much is freed, for example 20GB.");
        Option<bool> json = new("--json") { Description = "Write JSON for scripts and AI agents, and never ask.", Recursive = true };

        Command status = new("status", "Show how big each cache is and how much can go.");
        status.SetAction(result => result.GetValue(json) ? StatusAsJson(context) : Status(context));

        Option<bool> includeProtected = new("--include-protected") { Description = "Also clean NuGet packages that may not be downloadable again, such as those from a local folder." };

        Command clean = new("clean", "Show what can be deleted, and delete it once confirmed.") { days, yes, all, only, free, includeProtected };
        clean.SetAction(result => Clean(context, new(
            TimeSpan.FromDays(result.GetValue(days)),
            result.GetValue(yes),
            result.GetValue(all) ? int.MaxValue : PreviewLength,
            SplitNames(result.GetValue(only)),
            GetSize(result, free),
            result.GetValue(includeProtected),
            result.GetValue(json))));

        var schedule = ScheduleCommand.Create(context, json, c => Clean(c, new(TimeSpan.FromDays(DefaultDays), Confirmed: true, MaxItems: int.MaxValue, Cleanable, Free: null, IncludeProtected: false, Json: false)));

        return new("Cleans package caches without deleting packages you still use.") { status, clean, CreateRootsCommand(context, json), schedule, json };
    }

    private static string[] SplitNames(string? names) =>
        names?.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? Cleanable;

    private static Command CreateRootsCommand(CliContext context, Option<bool> json)
    {
        Argument<string[]> folders = new("folder") { Description = "A folder with your projects, at any depth.", Arity = ArgumentArity.OneOrMore };
        Command add = new("add", "Search a folder for projects from now on.") { folders };
        add.SetAction(result => Run(result, c => AddRoots(c, result.GetValue(folders)!)));
        Command remove = new("remove", "Stop searching a folder.") { folders };
        remove.SetAction(result => Run(result, c => RemoveRoots(c, result.GetValue(folders)!)));
        Command list = new("list", "Show the folders and how many projects they hold.");
        list.SetAction(result => Run(result, c => result.GetValue(json) ? ExitCode.Success : ListRoots(c)));
        Command scan = new("scan", "Search all folders for projects now.");
        scan.SetAction(result => Run(result, ScanRoots));
        return new("roots", "Choose where your projects are, so pkgsweep keeps the packages they need.") { add, remove, list, scan };

        int Run(ParseResult result, Func<CliContext, int> action)
        {
            if (!result.GetValue(json))
            {
                return action(context);
            }

            var exitCode = action(ForJson(context));
            if (exitCode == ExitCode.Success)
            {
                var saved = context.Projects.Load();
                WriteJson(context, new RootsReport(
                    JsonReports.FormatVersion,
                    saved.Roots,
                    saved.Projects.Count,
                    CountActive(context, saved.Projects),
                    saved.LastSearch,
                    saved.Roots.Count == 0 ? context.SuggestRoots() : null), JsonReports.Default.RootsReport);
            }

            return exitCode;
        }
    }

    /// <summary>Keeps standard output free for the JSON, and never asks.</summary>
    private static CliContext ForJson(CliContext context) => context with { Output = context.Error, AskUser = null };

    internal static void WriteJson<T>(CliContext context, T report, JsonTypeInfo<T> type) => context.Output.WriteLine(JsonSerializer.Serialize(report, type));

    private static int CountActive(CliContext context, IEnumerable<ProjectInfo> projects) =>
        projects.Count(p => context.Time.GetUtcNow() - p.LastActive <= TimeSpan.FromDays(DefaultDays));

    private static int AddRoots(CliContext context, string[] folders)
    {
        if (folders.FirstOrDefault(folder => !Directory.Exists(folder)) is { } missing)
        {
            context.Error.WriteLine($"There is no folder {missing}. Nothing was added.");
            return ExitCode.Failed;
        }

        context.Projects.Save(folders.Aggregate(context.Projects.Load(), (list, folder) => list.AddRoot(folder)));
        context.Output.WriteLine("Added. The next cleanup searches for projects first, or run 'pkgsweep roots scan' to do it now.");
        return ExitCode.Success;
    }

    private static int RemoveRoots(CliContext context, string[] folders)
    {
        var list = context.Projects.Load();
        foreach (var folder in folders)
        {
            if (list.RemoveRoot(folder) is not { } shorter)
            {
                context.Error.WriteLine($"{folder} isn't on the list. Nothing was removed.");
                return ExitCode.Failed;
            }

            list = shorter;
        }

        context.Projects.Save(list);
        context.Output.WriteLine("Removed from the list. The folder itself wasn't touched.");
        return ExitCode.Success;
    }

    private static int ListRoots(CliContext context)
    {
        var list = context.Projects.Load();
        if (list.Roots.Count == 0)
        {
            context.Output.WriteLine(HowToAddRoots);
            return ExitCode.Success;
        }

        foreach (var root in list.Roots)
        {
            context.Output.WriteLine(root);
        }

        context.Output.WriteLine(list.LastSearch is { } last
            ? $"{list.Projects.Count} projects, last searched {last.ToLocalTime():d}"
            : "Not searched yet. Run 'pkgsweep roots scan' to do it now.");
        return ExitCode.Success;
    }

    private static int ScanRoots(CliContext context)
    {
        var projects = UpdateProjects(context, searchAfter: TimeSpan.Zero);
        if (context.Projects.Load().Roots.Count > 0)
        {
            context.Output.WriteLine($"Found {projects.Count} projects, {CountActive(context, projects)} active in the last {DefaultDays} days.");
        }

        return ExitCode.Success;
    }

    /// <summary>Asks where the projects are the first time someone runs a cleanup in a terminal.</summary>
    private static void OfferRoots(CliContext context)
    {
        var list = context.Projects.Load();
        if (context.AskUser is null || list.Roots.Count > 0 || context.SuggestRoots() is not { Count: > 0 } suggested)
        {
            return;
        }

        context.Output.WriteLine("pkgsweep keeps the packages your projects need. Your projects seem to be in:");
        foreach (var (index, folder) in suggested.Index())
        {
            context.Output.WriteLine($"  {index + 1}  {folder}");
        }

        context.Output.Write("Search these? [Enter = all, numbers = only those, n = none] ");
        foreach (var folder in ChooseFolders(context.AskUser(), suggested))
        {
            list = list.AddRoot(folder);
        }

        context.Projects.Save(list);
    }

    private static IEnumerable<string> ChooseFolders(string? answer, IReadOnlyList<string> folders)
    {
        if (answer?.Trim().ToLowerInvariant() is "" or "y" or "yes")
        {
            return folders;
        }

        return (answer ?? "")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.TryParse(part, out var number) ? number : 0)
            .Where(number => number >= 1 && number <= folders.Count)
            .Select(number => folders[number - 1]);
    }

    /// <summary>Rechecks the known projects, and searches for new ones if the last search is too long ago.</summary>
    private static IReadOnlyList<ProjectInfo> UpdateProjects(CliContext context, TimeSpan searchAfter)
    {
        var list = context.Projects.Load();
        if (list.Roots.Count == 0)
        {
            context.Output.WriteLine(HowToAddRoots);
            if (context.SuggestRoots() is { Count: > 0 } suggested)
            {
                context.Output.WriteLine($"Folders that probably hold projects: {string.Join(", ", suggested)}");
            }

            return [];
        }

        var now = context.Time.GetUtcNow();
        if (list.LastSearch is not { } last || now - last >= searchAfter)
        {
            context.Output.WriteLine("Searching for projects. This can take a minute...");
        }

        var update = ProjectCatalog.Update(list, now, searchAfter);
        context.Projects.Save(update.List);
        foreach (var root in update.UnavailableRoots)
        {
            context.Output.WriteLine($"{root} isn't available, so pkgsweep uses what it knew about the projects there.");
        }

        return update.List.Projects;
    }

    private static int Status(CliContext context)
    {
        var plan = CreatePlan(context, TimeSpan.FromDays(DefaultDays), Cleanable, SearchInterval);
        foreach (var packages in plan.NuGet.Packages)
        {
            context.Output.WriteLine($"NuGet packages  {packages.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(FolderStats.MeasureSizeInParallel(packages.Folder))} in {packages.PackageCount} package versions");
            context.Output.WriteLine($"  {ByteSize.Format(packages.RemovableBytes)} can go ({packages.Removable.Count} versions)");
            if (packages.ProtectedCount > 0)
            {
                context.Output.WriteLine($"  {packages.ProtectedCount} versions are always kept because they may not be downloadable again");
            }

            WarnAboutAccessTimes(context, packages.Folder);
        }

        foreach (var cache in plan.NuGet.HttpCaches)
        {
            context.Output.WriteLine($"NuGet HTTP cache  {cache.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(FolderStats.MeasureSizeInParallel(cache.Folder))}, {ByteSize.Format(cache.RemovableBytes)} can go");
        }

        foreach (var npm in plan.Npm)
        {
            context.Output.WriteLine($"npm cache  {npm.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(FolderStats.MeasureSizeInParallel(npm.Folder))}, {ByteSize.Format(npm.RemovableBytes)} can go");
            ExplainWhatStays(context, npm);
        }

        foreach (var cache in context.Others.Find())
        {
            context.Output.WriteLine($"{cache.Name}  {cache.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(FolderStats.MeasureSizeInParallel(cache.Folder))}. {cache.HowToClean}");
        }

        context.Output.WriteLine(plan.RemovableBytes > 0
            ? $"{ByteSize.Format(plan.RemovableBytes)} can go in total. Run 'pkgsweep clean' for details."
            : "Nothing to clean.");
        return ExitCode.Success;
    }

    private static int StatusAsJson(CliContext context)
    {
        var plan = CreatePlan(ForJson(context), TimeSpan.FromDays(DefaultDays), Cleanable, SearchInterval);
        var caches = DescribeCaches(context, plan, maxItems: 0)
            .Concat(context.Others.Find().Select(o => new CacheReport(o.Name.ToLowerInvariant().Replace(' ', '-'), o.Folder, HowToClean: o.HowToClean)))
            .Select(c => c with { SizeBytes = FolderStats.MeasureSizeInParallel(c.Folder), Items = null });
        WriteJson(
            context,
            new StatusReport(JsonReports.FormatVersion, plan.RemovableBytes >= WorthCleaningBytes, plan.RemovableBytes, plan.NuGet.KnowsProjects, [.. caches]),
            JsonReports.Default.StatusReport);
        return ExitCode.Success;
    }

    private static IEnumerable<CacheReport> DescribeCaches(CliContext context, CleanupPlan plan, int maxItems) =>
    [
        .. plan.NuGet.Packages.Select(p => new CacheReport(
            "nuget-packages",
            p.Folder,
            RemovableBytes: p.RemovableBytes,
            RemovableItems: p.Removable.Count,
            ProtectedItems: p.ProtectedCount,
            LeftoverBytes: p.LeftoverBytes > 0 ? p.LeftoverBytes : null,
            AccessTimesRecorded: context.AreAccessTimesRecorded(p.Folder),
            Items: [.. p.Removable.Take(maxItems).Select(r => new ItemReport(r.Package.Id, r.Package.Version.ToString(), r.Size, r.Package.LastUsed, r.Reason == RemovalReason.NotNeeded ? "not-needed" : "old-version", r.Package.IsProtected ? true : null))])),
        .. plan.NuGet.HttpCaches.Select(c => new CacheReport("nuget-http-cache", c.Folder, RemovableBytes: c.RemovableBytes, RemovableItems: c.Stale.Count)),
        .. plan.Npm.Select(n => new CacheReport(
            "npm",
            n.Folder,
            RemovableBytes: n.RemovableBytes,
            RemovableItems: n.Files.Count + n.Tools.Count,
            LeftoverBytes: n.LeftoverBytes > 0 ? n.LeftoverBytes : null,
            AccessTimesRecorded: context.AreAccessTimesRecorded(n.Folder),
            Items: [.. n.Tools.Take(maxItems).Select(t => new ItemReport(Path.GetFileName(t.Path), null, t.Size, t.LastUsed, "not-used-recently"))])),
    ];

    private static int Clean(CliContext context, CleanOptions options)
    {
        var messages = options.Json ? ForJson(context) : context;
        if (options.Caches.Contains("nuget"))
        {
            OfferRoots(messages);
        }

        // Without access times, only a fresh search protects the packages of new projects.
        var recorded = context.Locations.GetGlobalPackagesFolders().All(context.AreAccessTimesRecorded);
        var plan = CreatePlan(messages, options.ActiveWithin, options.Caches, recorded ? SearchInterval : SearchIntervalWithoutAccessTimes, options.IncludeProtected);
        plan = options.Free is { } limit ? plan.LimitTo(limit) : plan;
        if (!options.Json)
        {
            ShowPlan(context, plan, options.MaxItems);
        }

        if (options.Free > plan.RemovableBytes)
        {
            messages.Output.WriteLine($"Only {ByteSize.Format(plan.RemovableBytes)} can go, less than the {ByteSize.Format(options.Free.Value)} you asked for.");
        }

        var delete = plan.RemovableBytes > 0 && (options.Confirmed || Confirm(messages));
        var (freed, skipped) = (0L, 0);
        if (delete)
        {
            using var cleanupLock = TryLock(context.LockFile);
            if (cleanupLock is null)
            {
                context.Error.WriteLine("Another cleanup is running. Nothing was deleted.");
                return ExitCode.Failed;
            }

            (freed, skipped) = Delete(messages, plan);
        }

        if (options.Json)
        {
            WriteJson(
                context,
                new CleanReport(JsonReports.FormatVersion, delete, plan.RemovableBytes, freed, skipped, options.Free, options.Caches.Contains("nuget") ? plan.NuGet.KnowsProjects : null, [.. DescribeCaches(context, plan, options.MaxItems)]),
                JsonReports.Default.CleanReport);
        }

        var missedTarget = (delete || options.Confirmed) && options.Free > freed;
        return skipped > 0 || missedTarget ? ExitCode.Incomplete : ExitCode.Success;
    }

    private static bool Confirm(CliContext context)
    {
        if (context.AskUser is null)
        {
            context.Output.WriteLine("Nothing was deleted. Add --yes to delete.");
            return false;
        }

        context.Output.Write("Delete? [y/N] ");
        if (context.AskUser()?.Trim().ToLowerInvariant() is "y" or "yes")
        {
            return true;
        }

        context.Output.WriteLine("Nothing was deleted.");
        return false;
    }

    /// <summary>Returns null when another cleanup holds the lock.</summary>
    private static FileStream? TryLock(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            return new(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void ShowPlan(CliContext context, CleanupPlan plan, int maxPackages)
    {
        foreach (var packages in plan.NuGet.Packages.Where(p => p.RemovableBytes > 0))
        {
            context.Output.WriteLine($"NuGet packages  {packages.Folder}");
            if (packages.LeftoverBytes > 0)
            {
                context.Output.WriteLine($"  {ByteSize.Format(packages.LeftoverBytes)} left over from an interrupted cleanup");
            }

            foreach (var group in packages.Removable.GroupBy(p => p.Reason).OrderBy(g => g.Key))
            {
                var description = (group.Key, plan.NuGet.KnowsProjects) switch
                {
                    (RemovalReason.NotNeeded, _) => "versions no active project needs",
                    (_, true) => "old versions of packages no project mentions",
                    _ => "old versions that weren't used recently",
                };
                context.Output.WriteLine($"  {ByteSize.Format(group.Sum(p => p.Size))} in {group.Count()} {description}");
            }

            if (packages.Removable.Count(p => p.Package.IsProtected) is > 0 and var risky)
            {
                context.Output.WriteLine($"  Careful: {risky} of them may not be downloadable again");
            }

            foreach (var (package, size, _) in packages.Removable.Take(maxPackages))
            {
                context.Output.WriteLine($"  {ByteSize.Format(size),10}  {package.Id} {package.Version}");
            }

            if (packages.Removable.Count > maxPackages)
            {
                context.Output.WriteLine($"  ... and {packages.Removable.Count - maxPackages} more (--all lists them)");
            }

            WarnAboutAccessTimes(context, packages.Folder);
        }

        foreach (var cache in plan.NuGet.HttpCaches.Where(c => c.Stale.Count > 0))
        {
            context.Output.WriteLine($"NuGet HTTP cache  {cache.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(cache.RemovableBytes)} in {cache.Stale.Count} downloads NuGet no longer uses");
        }

        foreach (var npm in plan.Npm.Where(n => n.RemovableBytes > 0 || n.UncheckedTools > 0 || !n.IsKnownFormat))
        {
            context.Output.WriteLine($"npm cache  {npm.Folder}");
            if (npm.LeftoverBytes > 0)
            {
                context.Output.WriteLine($"  {ByteSize.Format(npm.LeftoverBytes)} left over from an interrupted cleanup");
            }

            if (npm.Files.Count > 0)
            {
                context.Output.WriteLine($"  {ByteSize.Format(npm.Files.Sum(f => f.Size))} in {npm.Files.Count} files that are old or that npm no longer lists");
            }

            if (npm.Tools.Count > 0)
            {
                context.Output.WriteLine($"  {ByteSize.Format(npm.Tools.Sum(t => t.Size))} in {npm.Tools.Count} npx tools not used recently");
            }

            ExplainWhatStays(context, npm);
        }

        context.Output.WriteLine(plan.RemovableBytes > 0 ? $"Total: {ByteSize.Format(plan.RemovableBytes)}" : "Nothing to clean.");
    }

    private static (long Freed, int Skipped) Delete(CliContext context, CleanupPlan plan)
    {
        var freed = 0L;
        var skipped = 0;
        foreach (var packages in plan.NuGet.Packages)
        {
            var result = PackageRemover.Remove(packages.Folder, packages.Removable.Select(p => p.Package));
            freed += result.FreedBytes;
            skipped += result.Skipped.Count + result.LeftInTrash;
            if (result.LeftInTrash > 0)
            {
                context.Output.WriteLine($"{result.LeftInTrash} packages are out of the cache but not fully deleted, because the drive was too slow or files were in use. Run 'pkgsweep clean' later to finish.");
            }

            foreach (var (package, reason) in result.Skipped)
            {
                var explanation = reason == SkipReason.InUse ? "in use" : "used just now";
                context.Output.WriteLine($"Skipped {package.Id} {package.Version}: {explanation}");
            }
        }

        foreach (var cache in plan.NuGet.HttpCaches)
        {
            var (freedBytes, failed) = FileRemover.Remove(cache.Folder, cache.Stale);
            freed += freedBytes;
            skipped += failed;
            if (failed > 0)
            {
                context.Output.WriteLine($"Skipped {failed} files in {cache.Folder}: in use, or the drive was too slow");
            }
        }

        foreach (var npm in plan.Npm)
        {
            var (freedBytes, notDeleted) = npm.Remove();
            freed += freedBytes;
            skipped += notDeleted;
            if (notDeleted > 0)
            {
                context.Output.WriteLine($"Skipped {notDeleted} items in {npm.Folder}: in use, or the drive was too slow");
            }
        }

        context.Output.WriteLine($"Freed {ByteSize.Format(freed)}.");
        return (freed, skipped);
    }

    private static CleanupPlan CreatePlan(CliContext context, TimeSpan activeWithin, string[] caches, TimeSpan searchAfter, bool includeProtected = false)
    {
        var now = context.Time.GetUtcNow();
        return new(
            caches.Contains("nuget") ? CreateNuGetPlan(context, now, activeWithin, searchAfter, includeProtected) : new([], [], KnowsProjects: false),
            caches.Contains("npm") ? [.. context.Npm.GetCacheFolders().Select(f => NpmPlan.Create(f, now, activeWithin, context.AreAccessTimesRecorded(f)))] : []);
    }

    private static NuGetPlan CreateNuGetPlan(CliContext context, DateTimeOffset now, TimeSpan activeWithin, TimeSpan searchAfter, bool includeProtected)
    {
        var projects = UpdateProjects(context, searchAfter);
        foreach (var project in projects.Where(p => !p.IsReadable && now - p.LastActive <= activeWithin))
        {
            context.Output.WriteLine($"Can't read {project.ObjFolder}, so pkgsweep keeps the latest version of every package to be safe.");
        }

        return NuGetPlan.Create(context.Locations, projects, now, activeWithin, includeProtected);
    }

    private static void ExplainWhatStays(CliContext context, NpmPlan npm)
    {
        if (!npm.IsKnownFormat)
        {
            context.Output.WriteLine("  npm uses a newer cache format that pkgsweep doesn't know yet, so the downloads stay.");
        }

        if (npm.UncheckedTools > 0)
        {
            context.Output.WriteLine($"  Note: {npm.UncheckedTools} npx tools stay, because this drive doesn't record when they were last used.");
        }
    }

    private static void WarnAboutAccessTimes(CliContext context, string folder)
    {
        if (!context.AreAccessTimesRecorded(folder))
        {
            context.Output.WriteLine("  Note: this drive doesn't record access times, so \"used\" means \"installed\" here.");
        }
    }

    private sealed record CleanOptions(TimeSpan ActiveWithin, bool Confirmed, int MaxItems, string[] Caches, long? Free, bool IncludeProtected, bool Json);
}
