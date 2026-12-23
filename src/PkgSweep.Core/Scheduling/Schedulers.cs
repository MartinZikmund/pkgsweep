namespace PkgSweep.Core.Scheduling;

public static class Schedulers
{
    public static IScheduler ForCurrentUser()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsTaskScheduler(SystemTools.Run);
        }

        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new LaunchAgentScheduler(SystemTools.Run, Path.Combine(home, "Library", "LaunchAgents"));
        }

        return ForLinux(SystemTools.Run, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify));
    }

    internal static IScheduler ForLinux(ProcessRunner run, string configFolder)
    {
        // Fails without systemd, and also in containers or sessions where systemd doesn't manage the user.
        if (run("systemctl", "--user", "show-environment").ExitCode == 0)
        {
            return new SystemdScheduler(run, Path.Combine(configFolder, "systemd", "user"));
        }

        return run("crontab", "-l").ExitCode != SystemTools.NotFound
            ? new CronScheduler(run)
            : throw new IOException("Scheduling needs systemd or cron, and this system has neither.");
    }
}
