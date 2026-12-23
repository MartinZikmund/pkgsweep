using System.CommandLine;
using PkgSweep.Core;
using PkgSweep.Core.NuGet;

namespace PkgSweep.Cli;

/// <summary>Everything the commands need from the outside world.</summary>
/// <param name="AskUser">Reads an answer, or null when nobody is there to answer.</param>
public sealed record CliContext(
    NuGetLocations Locations,
    TimeProvider Time,
    TextWriter Output,
    TextWriter Error,
    Func<string?>? AskUser,
    Func<string, bool> AreAccessTimesRecorded);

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

    public static int Run(string[] args, CliContext context)
    {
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            context.Error.WriteLine(e.Message);
            return ExitCode.Failed;
        }
    }

    private static RootCommand CreateRootCommand(CliContext context)
    {
        Option<int> days = new("--days")
        {
            Description = "Keep packages used in the last N days.",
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

        Command status = new("status", "Show how big each cache is and how much can go.");
        status.SetAction(_ => Status(context));

        Command clean = new("clean", "Show what can be deleted, and delete it once confirmed.") { days, yes, all };
        clean.SetAction(result => Clean(context, TimeSpan.FromDays(result.GetValue(days)), result.GetValue(yes), result.GetValue(all)));

        return new("Cleans package caches without deleting packages you still use.") { status, clean };
    }

    private static int Status(CliContext context)
    {
        var plan = CreatePlan(context, TimeSpan.FromDays(DefaultDays));
        foreach (var packages in plan.Packages)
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

        foreach (var cache in plan.HttpCaches)
        {
            context.Output.WriteLine($"NuGet HTTP cache  {cache.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(FolderStats.MeasureSizeInParallel(cache.Folder))}, {ByteSize.Format(cache.RemovableBytes)} can go");
        }

        context.Output.WriteLine(plan.RemovableBytes > 0
            ? $"{ByteSize.Format(plan.RemovableBytes)} can go in total. Run 'pkgsweep clean' for details."
            : "Nothing to clean.");
        return ExitCode.Success;
    }

    private static int Clean(CliContext context, TimeSpan keepUsedWithin, bool confirmed, bool showAll)
    {
        var plan = CreatePlan(context, keepUsedWithin);
        if (plan.RemovableBytes == 0)
        {
            context.Output.WriteLine("Nothing to clean.");
            return ExitCode.Success;
        }

        ShowPlan(context, plan, showAll ? int.MaxValue : PreviewLength);
        if (!confirmed)
        {
            if (context.AskUser is null)
            {
                context.Output.WriteLine("Nothing was deleted. Add --yes to delete.");
                return ExitCode.Success;
            }

            context.Output.Write("Delete? [y/N] ");
            if (context.AskUser()?.Trim().ToLowerInvariant() is not ("y" or "yes"))
            {
                context.Output.WriteLine("Nothing was deleted.");
                return ExitCode.Success;
            }
        }

        return Delete(context, plan);
    }

    private static void ShowPlan(CliContext context, NuGetPlan plan, int maxPackages)
    {
        foreach (var packages in plan.Packages.Where(p => p.RemovableBytes > 0))
        {
            context.Output.WriteLine($"NuGet packages  {packages.Folder}");
            if (packages.LeftoverBytes > 0)
            {
                context.Output.WriteLine($"  {ByteSize.Format(packages.LeftoverBytes)} left over from an interrupted cleanup");
            }

            context.Output.WriteLine($"  {ByteSize.Format(packages.RemovableBytes - packages.LeftoverBytes)} in {packages.Removable.Count} old versions that weren't used recently");
            foreach (var (package, size) in packages.Removable.Take(maxPackages))
            {
                context.Output.WriteLine($"  {ByteSize.Format(size),10}  {package.Id} {package.Version}");
            }

            if (packages.Removable.Count > maxPackages)
            {
                context.Output.WriteLine($"  ... and {packages.Removable.Count - maxPackages} more (--all lists them)");
            }

            WarnAboutAccessTimes(context, packages.Folder);
        }

        foreach (var cache in plan.HttpCaches.Where(c => c.Stale.Count > 0))
        {
            context.Output.WriteLine($"NuGet HTTP cache  {cache.Folder}");
            context.Output.WriteLine($"  {ByteSize.Format(cache.RemovableBytes)} in {cache.Stale.Count} downloads NuGet no longer uses");
        }

        context.Output.WriteLine($"Total: {ByteSize.Format(plan.RemovableBytes)}");
    }

    private static int Delete(CliContext context, NuGetPlan plan)
    {
        var freed = 0L;
        var skipped = 0;
        foreach (var packages in plan.Packages)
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

        foreach (var cache in plan.HttpCaches)
        {
            var (freedBytes, failed) = HttpCacheFolder.Remove(cache.Folder, cache.Stale);
            freed += freedBytes;
            skipped += failed;
            if (failed > 0)
            {
                context.Output.WriteLine($"Skipped {failed} files in {cache.Folder}: in use, or the drive was too slow");
            }
        }

        context.Output.WriteLine($"Freed {ByteSize.Format(freed)}.");
        return skipped > 0 ? ExitCode.Incomplete : ExitCode.Success;
    }

    private static NuGetPlan CreatePlan(CliContext context, TimeSpan keepUsedWithin) =>
        NuGetPlan.Create(context.Locations, context.Time.GetUtcNow(), keepUsedWithin);

    private static void WarnAboutAccessTimes(CliContext context, string folder)
    {
        if (!context.AreAccessTimesRecorded(folder))
        {
            context.Output.WriteLine("  Note: this drive doesn't record access times, so \"used\" means \"installed\" here.");
        }
    }
}
