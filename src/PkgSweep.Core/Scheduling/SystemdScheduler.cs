namespace PkgSweep.Core.Scheduling;

/// <summary>Linux with systemd. Runs while the user is logged in, and catches up on missed runs.</summary>
public sealed class SystemdScheduler(ProcessRunner run, string unitsFolder) : IScheduler
{
    private const string TimerName = "pkgsweep.timer";

    private readonly string _timer = Path.Combine(unitsFolder, TimerName);
    private readonly string _service = Path.Combine(unitsFolder, "pkgsweep.service");

    public string Name => "systemd";

    public void Install(Frequency frequency, ScheduledCommand command)
    {
        var calendar = frequency switch
        {
            Frequency.Daily => "*-*-*",
            Frequency.Weekly => "Mon *-*-*",
            _ => "*-*-01",
        };
        var executable = command.Executable.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%");
        Directory.CreateDirectory(unitsFolder);

        // Exit code 3 means that some packages were in use, which is no failure.
        WriteLines(
            _service,
            "[Unit]",
            "Description=Clean package caches with pkgsweep",
            "",
            "[Service]",
            "Type=oneshot",
            $"ExecStart=\"{executable}\" {string.Join(' ', command.Arguments)}",
            "SuccessExitStatus=3",
            "Nice=19",
            "IOSchedulingClass=idle");
        WriteLines(
            _timer,
            "[Unit]",
            "Description=Clean package caches with pkgsweep",
            "",
            "[Timer]",
            $"OnCalendar={calendar} 12:00:00",
            "Persistent=true",
            "",
            "[Install]",
            "WantedBy=timers.target");
        run.RunOrThrow("systemctl", "--user", "daemon-reload");
        run.RunOrThrow("systemctl", "--user", "enable", "--now", TimerName);
    }

    public void Remove()
    {
        if (!File.Exists(_timer))
        {
            return;
        }

        run.RunOrThrow("systemctl", "--user", "disable", "--now", TimerName);
        File.Delete(_timer);
        File.Delete(_service);
        run.RunOrThrow("systemctl", "--user", "daemon-reload");
    }

    public bool IsInstalled() => File.Exists(_timer) && run("systemctl", "--user", "is-enabled", TimerName).ExitCode == 0;

    private static void WriteLines(string file, params string[] lines) => File.WriteAllText(file, string.Join('\n', lines) + "\n");
}
