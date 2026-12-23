using System.Xml.Linq;
using PkgSweep.Core.Scheduling;

namespace PkgSweep.Tests.Scheduling;

[TestClass]
public sealed class SchedulerTests
{
    private static readonly ScheduledCommand Command = new("/my tools/100% & more/pkgsweep", ["schedule", "run"]);

    private readonly TempFolder _root = new();
    private readonly List<string> _calls = [];
    private readonly Dictionary<string, ProcessResult> _results = [];
    private readonly Dictionary<string, string> _files = [];

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    [DataRow(Frequency.Daily, "ScheduleByDay")]
    [DataRow(Frequency.Weekly, "ScheduleByWeek")]
    [DataRow(Frequency.Monthly, "ScheduleByMonth")]
    public void Windows_RegistersATaskForTheCurrentUser(Frequency frequency, string trigger)
    {
        new WindowsTaskScheduler(Run).Install(frequency, Command);

        StringAssert.StartsWith(_calls.Single(), "schtasks /Create /TN pkgsweep /F /XML ");
        var task = XDocument.Parse(_files.Values.Single());
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.HasCount(1, task.Descendants(ns + trigger));
        Assert.AreEqual("LeastPrivilege", task.Descendants(ns + "RunLevel").Single().Value);
        Assert.AreEqual("true", task.Descendants(ns + "StartWhenAvailable").Single().Value);
        StringAssert.EndsWith(task.Descendants(ns + "Command").Single().Value, "conhost.exe");
        Assert.AreEqual("--headless \"/my tools/100% & more/pkgsweep\" schedule run", task.Descendants(ns + "Arguments").Single().Value);
        Assert.IsFalse(File.Exists(_files.Keys.Single()), "The temporary file should be gone.");
    }

    [TestMethod]
    public void Windows_RemovesAndFindsTheTask()
    {
        WindowsTaskScheduler scheduler = new(Run);
        Assert.IsTrue(scheduler.IsInstalled());
        scheduler.Remove();
        _results["schtasks /Query"] = new(1);
        Assert.IsFalse(scheduler.IsInstalled());

        CollectionAssert.Contains(_calls, "schtasks /Delete /TN pkgsweep /F");
    }

    [TestMethod]
    [DataRow(Frequency.Daily, "Hour Minute")]
    [DataRow(Frequency.Weekly, "Hour Minute Weekday")]
    [DataRow(Frequency.Monthly, "Hour Minute Day")]
    public void Mac_WritesAndLoadsALaunchAgent(Frequency frequency, string keys)
    {
        _results["id -u"] = new(0, "501\n");
        LaunchAgentScheduler scheduler = new(Run, Path.Combine(_root.Path, "LaunchAgents"));

        scheduler.Install(frequency, Command);

        var file = Directory.GetFiles(Path.Combine(_root.Path, "LaunchAgents")).Single();
        var plist = XDocument.Load(file);
        CollectionAssert.AreEqual(new[] { Command.Executable, "schedule", "run" }, plist.Descendants("array").Single().Elements("string").Select(e => e.Value).ToArray());
        CollectionAssert.AreEquivalent(keys.Split(' '), plist.Descendants("dict").Last().Elements("key").Select(e => e.Value).ToArray());
        Assert.AreEqual($"launchctl bootstrap gui/501 {file}", _calls[^1]);

        scheduler.Remove();
        StringAssert.StartsWith(_calls[^1], "launchctl bootout gui/501/");
        Assert.IsFalse(File.Exists(file));
    }

    [TestMethod]
    [DataRow(Frequency.Daily, "*-*-* 12:00:00")]
    [DataRow(Frequency.Weekly, "Mon *-*-* 12:00:00")]
    [DataRow(Frequency.Monthly, "*-*-01 12:00:00")]
    public void Linux_WritesAndEnablesASystemdTimer(Frequency frequency, string calendar)
    {
        SystemdScheduler scheduler = new(Run, Path.Combine(_root.Path, "user"));

        scheduler.Install(frequency, Command);

        var timer = File.ReadAllText(Path.Combine(_root.Path, "user", "pkgsweep.timer"));
        StringAssert.Contains(timer, $"OnCalendar={calendar}\n");
        StringAssert.Contains(timer, "Persistent=true\n");
        StringAssert.Contains(File.ReadAllText(Path.Combine(_root.Path, "user", "pkgsweep.service")), "ExecStart=\"/my tools/100%% & more/pkgsweep\" schedule run\n");
        CollectionAssert.AreEqual(new[] { "systemctl --user daemon-reload", "systemctl --user enable --now pkgsweep.timer" }, _calls);

        scheduler.Remove();
        CollectionAssert.Contains(_calls, "systemctl --user disable --now pkgsweep.timer");
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(_root.Path, "user")));
    }

    [TestMethod]
    [DataRow(Frequency.Daily, "0 12 * * *")]
    [DataRow(Frequency.Weekly, "0 12 * * 1")]
    [DataRow(Frequency.Monthly, "0 12 1 * *")]
    public void Cron_ReplacesItsOwnLineAndKeepsEverythingElse(Frequency frequency, string time)
    {
        const string Others = "MAILTO=me\n# backups\n0 3 * * * /usr/bin/backup\n";
        _results["crontab -l"] = new(0, Others + "0 12 * * * '/old/pkgsweep' schedule run # pkgsweep\n");

        new CronScheduler(Run).Install(frequency, Command);

        Assert.AreEqual($"{Others}{time} '/my tools/100\\% & more/pkgsweep' schedule run # pkgsweep\n", _files.Values.Single());
    }

    [TestMethod]
    public void Cron_StartsWithAnEmptyCrontab()
    {
        _results["crontab -l"] = new(1, "", "no crontab for me\n");
        CronScheduler scheduler = new(Run);

        Assert.IsFalse(scheduler.IsInstalled());
        scheduler.Install(Frequency.Daily, Command);

        Assert.HasCount(1, _files.Values.Single().TrimEnd('\n').Split('\n'));
    }

    [TestMethod]
    public void Cron_ChangesNothingWhenItCannotReadTheCrontab()
    {
        _results["crontab -l"] = new(1, "", "permission denied\n");
        CronScheduler scheduler = new(Run);

        Assert.ThrowsExactly<IOException>(() => scheduler.Install(Frequency.Daily, Command));
        Assert.ThrowsExactly<IOException>(scheduler.Remove);

        Assert.IsTrue(_calls.All(c => c == "crontab -l"));
    }

    [TestMethod]
    public void Cron_RemovesOnlyItsOwnLine()
    {
        _results["crontab -l"] = new(0, "0 3 * * * /usr/bin/backup\n0 12 * * * '/old/pkgsweep' schedule run # pkgsweep\n");
        CronScheduler scheduler = new(Run);

        Assert.IsTrue(scheduler.IsInstalled());
        scheduler.Remove();

        Assert.AreEqual("0 3 * * * /usr/bin/backup\n", _files.Values.Single());
    }

    [TestMethod]
    public void AFailingSystemToolIsReported()
    {
        _results["schtasks /Create"] = new(1, "", "ERROR: Access is denied.");

        var error = Assert.ThrowsExactly<IOException>(() => new WindowsTaskScheduler(Run).Install(Frequency.Daily, Command));

        StringAssert.Contains(error.Message, "Access is denied");
    }

    [TestMethod]
    [DataRow(0, 0, "systemd")]
    [DataRow(1, 0, "cron")]
    [DataRow(SystemTools.NotFound, 1, "cron")]
    public void Linux_PrefersSystemdOverCron(int systemd, int cron, string expected)
    {
        _results["systemctl"] = new(systemd);
        _results["crontab"] = new(cron);

        Assert.AreEqual(expected, Schedulers.ForLinux(Run, _root.Path).Name);
    }

    [TestMethod]
    public void Linux_WithoutSystemdAndCron_SaysSo()
    {
        _results["systemctl"] = _results["crontab"] = new(SystemTools.NotFound);

        Assert.ThrowsExactly<IOException>(() => Schedulers.ForLinux(Run, _root.Path));
    }

    [TestMethod]
    public void Mac_LeavesNoAgentBehindWhenLoadingFails()
    {
        _results["launchctl bootstrap"] = new(5, "", "Input/output error");

        Assert.ThrowsExactly<IOException>(() => new LaunchAgentScheduler(Run, _root.Path).Install(Frequency.Daily, Command));

        Assert.IsEmpty(Directory.GetFiles(_root.Path));
    }

    private ProcessResult Run(string file, params string[] arguments)
    {
        var call = string.Join(' ', [file, .. arguments]);
        _calls.Add(call);

        // The schedulers hand these over as temporary files, so read them before they're deleted.
        if (file is "schtasks" or "crontab" && arguments.LastOrDefault(File.Exists) is { } input)
        {
            _files[input] = File.ReadAllText(input);
        }

        return _results.FirstOrDefault(r => call.StartsWith(r.Key, StringComparison.Ordinal)).Value ?? new(0);
    }
}
