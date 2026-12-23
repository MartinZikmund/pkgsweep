using System.CommandLine;
using System.Globalization;
using PkgSweep.Core;
using PkgSweep.Core.Scheduling;

namespace PkgSweep.Cli;

/// <param name="GetScheduler">Finds the system's scheduler, which can mean running a program.</param>
/// <param name="Executable">The running pkgsweep.</param>
/// <param name="GetFreeSpace">Returns the free bytes on the drive of a folder.</param>
public sealed record ScheduleContext(Func<IScheduler> GetScheduler, string Executable, string SettingsFile, string LogFile, Func<string, long> GetFreeSpace);

internal static class ScheduleCommand
{
    private const long MaxLogBytes = 256 * 1024;

    /// <param name="clean">Cleans without asking.</param>
    public static Command Create(CliContext context, Option<bool> json, Func<CliContext, int> clean)
    {
        var whenFreeBelow = CliApp.CreateSizeOption("--when-free-below", "Clean only when a drive has less free space than this, for example 50GB.");
        Command status = new("status", "Show the current schedule.");
        status.SetAction(result => Run(result, _ => { }));
        Command off = new("off", "Stop the scheduled cleanup.");
        off.SetAction(result => Run(result, TurnOff));

        // Only the system's scheduler needs this one.
        Command run = new("run", "Do the scheduled cleanup now.") { Hidden = true };
        run.SetAction(_ => RunNow(context, clean));

        return new("schedule", "Clean regularly in the background.")
        {
            CreateFrequency(Frequency.Daily, "Clean every day at noon."),
            CreateFrequency(Frequency.Weekly, "Clean every Monday at noon."),
            CreateFrequency(Frequency.Monthly, "Clean on the first day of each month at noon."),
            off,
            status,
            run,
        };

        Command CreateFrequency(Frequency frequency, string description)
        {
            Command command = new(GetName(frequency), description) { whenFreeBelow };
            command.SetAction(result => Run(result, scheduler => TurnOn(context, scheduler, new(frequency, CliApp.GetSize(result, whenFreeBelow)))));
            return command;
        }

        int Run(ParseResult result, Action<IScheduler> change)
        {
            var scheduler = context.Schedule.GetScheduler();
            change(scheduler);
            var settings = ScheduleSettings.Load(context.Schedule.SettingsFile);
            var isActive = settings is not null && scheduler.IsInstalled();
            if (result.GetValue(json))
            {
                CliApp.WriteJson(
                    context,
                    new ScheduleReport(JsonReports.FormatVersion, isActive, settings is null ? null : GetName(settings.Frequency), settings?.WhenFreeBelow, scheduler.Name, context.Schedule.LogFile),
                    JsonReports.Default.ScheduleReport);
            }
            else
            {
                Describe(context, scheduler, settings, isActive);
            }

            return ExitCode.Success;
        }

        void TurnOff(IScheduler scheduler)
        {
            scheduler.Remove();
            File.Delete(context.Schedule.SettingsFile);
        }
    }

    private static string GetName(Frequency frequency) => frequency.ToString().ToLowerInvariant();

    private static void TurnOn(CliContext context, IScheduler scheduler, ScheduleSettings settings)
    {
        var executable = InstalledTool.GetStablePath(context.Schedule.Executable, context.Locations.GetGlobalPackagesFolders());
        scheduler.Install(settings.Frequency, new(executable, ["schedule", "run"]));
        settings.Save(context.Schedule.SettingsFile);
    }

    private static void Describe(CliContext context, IScheduler scheduler, ScheduleSettings? settings, bool isActive)
    {
        if (settings is null)
        {
            context.Output.WriteLine("No cleanup is scheduled. Run 'pkgsweep schedule weekly' to start.");
            return;
        }

        var name = GetName(settings.Frequency);
        if (!isActive)
        {
            context.Output.WriteLine($"The {name} cleanup is missing from {scheduler.Name}, so it won't run. Run 'pkgsweep schedule {name}' to set it up again.");
            return;
        }

        var condition = settings.WhenFreeBelow is { } limit ? $", when a drive has less than {ByteSize.Format(limit)} free" : "";
        context.Output.WriteLine($"Cleanup runs {name} at noon with {scheduler.Name}{condition}.");
        context.Output.WriteLine($"Each run is logged in {context.Schedule.LogFile}");
    }

    private static int RunNow(CliContext context, Func<CliContext, int> clean)
    {
        // Without settings, this is a leftover of a schedule that was turned off.
        if (ScheduleSettings.Load(context.Schedule.SettingsFile) is not { } settings)
        {
            context.Error.WriteLine("No cleanup is scheduled, so nothing was deleted.");
            return ExitCode.Failed;
        }

        using var log = OpenLog(context.Schedule.LogFile);
        log.WriteLine($"=== {context.Time.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
        try
        {
            if (settings.WhenFreeBelow is { } limit && GetLowestFreeSpace(context) is var free && free >= limit)
            {
                log.WriteLine($"Nothing to do: there is enough free space, at least {ByteSize.Format(free)}.");
                return ExitCode.Success;
            }

            return clean(context with { Output = log, Error = log, AskUser = null });
        }
        catch (Exception e) when (CliApp.IsExpected(e))
        {
            log.WriteLine(e.Message);
            throw;
        }
        finally
        {
            log.WriteLine();
        }
    }

    private static long GetLowestFreeSpace(CliContext context) =>
        context.Locations.GetGlobalPackagesFolders()
            .Concat(context.Locations.GetHttpCacheFolders())
            .Concat(context.Npm.GetCacheFolders())
            .Select(context.Schedule.GetFreeSpace)
            .DefaultIfEmpty(long.MaxValue)
            .Min();

    private static StreamWriter OpenLog(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (File.Exists(file) && new FileInfo(file).Length > MaxLogBytes)
        {
            File.Move(file, file + ".old", overwrite: true);
        }

        return new(file, append: true) { AutoFlush = true };
    }
}
