namespace PkgSweep.Core.Scheduling;

/// <summary>Linux without systemd. Doesn't catch up on missed runs.</summary>
public sealed class CronScheduler(ProcessRunner run) : IScheduler
{
    private const string Marker = " # pkgsweep";

    public string Name => "cron";

    public void Install(Frequency frequency, ScheduledCommand command)
    {
        var time = frequency switch
        {
            Frequency.Daily => "0 12 * * *",
            Frequency.Weekly => "0 12 * * 1",
            _ => "0 12 1 * *",
        };

        // Cron turns a plain % into a line break.
        var executable = command.Executable.Replace("'", "'\\''").Replace("%", "\\%");
        Write([.. ReadLines().Where(line => !IsOurs(line)), $"{time} '{executable}' {string.Join(' ', command.Arguments)}{Marker}"]);
    }

    public void Remove()
    {
        var lines = ReadLines();
        if (lines.Any(IsOurs))
        {
            Write([.. lines.Where(line => !IsOurs(line))]);
        }
    }

    public bool IsInstalled() => ReadLines().Any(IsOurs);

    private static bool IsOurs(string line) => line.EndsWith(Marker, StringComparison.Ordinal);

    /// <summary>Writing replaces the user's whole crontab, so anything but a clean read has to stop here.</summary>
    private List<string> ReadLines()
    {
        var result = run("crontab", "-l");
        if (result.ExitCode != 0)
        {
            return result.Error.Contains("no crontab for", StringComparison.OrdinalIgnoreCase)
                ? []
                : throw new IOException($"Couldn't read the crontab, so nothing was changed: {result.Error.Trim()}");
        }

        List<string> lines = [.. result.Output.Split('\n')];
        if (lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private void Write(IReadOnlyList<string> lines)
    {
        // On Linux, only the current user can read this file.
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, string.Concat(lines.Select(line => line + "\n")));
            run.RunOrThrow("crontab", file);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
