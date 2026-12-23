using System.Text.Json;
using PkgSweep.Cli;
using PkgSweep.Core.Scheduling;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliScheduleTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = Now.AddDays(-365);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly FakeScheduler _scheduler = new();
    private long _freeSpace = 100L << 30;
    private string _package = null!;
    private string _executable = "/tools/pkgsweep";

    [TestInitialize]
    public void Initialize()
    {
        var packages = Path.Combine(_root.Path, "home", ".nuget", "packages");
        _package = PackageFiles.Write(packages, "moq", "1.0.0", written: Old, accessed: Old);
        PackageFiles.Write(packages, "moq", "2.0.0", written: Old, accessed: Old);
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    [DataRow("daily", Frequency.Daily)]
    [DataRow("weekly", Frequency.Weekly)]
    [DataRow("monthly", Frequency.Monthly)]
    public void Schedule_InstallsItself_AndStatusShowsIt(string name, Frequency expected)
    {
        Assert.AreEqual(ExitCode.Success, Run("schedule", name));

        Assert.AreEqual(expected, _scheduler.Installed);
        Assert.AreEqual("/tools/pkgsweep schedule run", string.Join(' ', [_scheduler.Command!.Executable, .. _scheduler.Command.Arguments]));
        Assert.IsTrue(Directory.Exists(_package));
        Run("schedule", "status");
        StringAssert.Contains(_output.ToString(), name);
        StringAssert.Contains(_output.ToString(), "Fake Scheduler");
    }

    [TestMethod]
    public void Schedule_Off_RemovesIt()
    {
        Run("schedule", "daily");

        Assert.AreEqual(ExitCode.Success, Run("schedule", "off"));

        Assert.IsNull(_scheduler.Installed);
        Run("schedule", "status");
        StringAssert.Contains(_output.ToString(), "No cleanup is scheduled");
        Assert.AreEqual(ExitCode.Success, Run("schedule", "off"));
    }

    [TestMethod]
    public void Schedule_ThatFails_IsNotRemembered()
    {
        _scheduler.Fails = true;

        Assert.AreEqual(ExitCode.Failed, Run("schedule", "daily"));

        StringAssert.Contains(_error.ToString(), "refused");
        Run("schedule", "status");
        StringAssert.Contains(_output.ToString(), "No cleanup is scheduled");
    }

    [TestMethod]
    public void Status_SaysWhenTheSystemLostTheSchedule()
    {
        Run("schedule", "weekly");
        _scheduler.Remove();

        Run("schedule", "status");
        StringAssert.Contains(_output.ToString(), "won't run");
        Run("schedule", "status", "--json");
        Assert.IsFalse(ReadJson().GetProperty("active").GetBoolean());
    }

    [TestMethod]
    [DataRow("off")]
    [DataRow("daily")]
    public void ADamagedSchedule_DeletesNothing_AndCanBeReplaced(string replacement)
    {
        File.WriteAllText(Path.Combine(_root.Path, "schedule.json"), "{ oops");

        Assert.AreEqual(ExitCode.Failed, Run("schedule", "run"));
        Assert.IsTrue(Directory.Exists(_package));
        Assert.AreEqual(ExitCode.Success, Run("schedule", replacement));
    }

    [TestMethod]
    public void Run_CleansAndLogsWhatItDeletedAndWhy()
    {
        Run("schedule", "daily");

        Assert.AreEqual(ExitCode.Success, Run("schedule", "run"));

        Assert.IsFalse(Directory.Exists(_package));
        var log = File.ReadAllText(LogFile);
        StringAssert.Contains(log, "2026-12-23");
        StringAssert.Contains(log, "moq 1.0.0");
        StringAssert.Contains(log, "old versions");
        StringAssert.Contains(log, "Freed");
    }

    [TestMethod]
    [DataRow(60, true)]
    [DataRow(40, false)]
    public void Run_WithALimit_CleansOnlyWhenSpaceIsLow(int freeGigabytes, bool packageStays)
    {
        Run("schedule", "daily", "--when-free-below", "50GB");
        _freeSpace = (long)freeGigabytes << 30;

        Assert.AreEqual(ExitCode.Success, Run("schedule", "run"));

        Assert.AreEqual(packageStays, Directory.Exists(_package));
        StringAssert.Contains(File.ReadAllText(LogFile), packageStays ? "enough free space" : "Freed");
    }

    [TestMethod]
    public void Run_WithoutASchedule_DeletesNothing()
    {
        Assert.AreEqual(ExitCode.Failed, Run("schedule", "run"));

        Assert.IsTrue(Directory.Exists(_package));
    }

    [TestMethod]
    public void Run_LogsErrors()
    {
        Run("schedule", "daily");
        File.WriteAllText(Path.Combine(_root.Path, "projects.json"), "{ oops");

        Assert.AreEqual(ExitCode.Failed, Run("schedule", "run"));

        Assert.IsTrue(Directory.Exists(_package));
        StringAssert.Contains(File.ReadAllText(LogFile), "damaged");
    }

    [TestMethod]
    public void Run_KeepsTheLogSmall()
    {
        Run("schedule", "daily");
        File.WriteAllText(LogFile, new string('x', 300 * 1024));

        Run("schedule", "run");

        Assert.IsLessThan(100 * 1024, new FileInfo(LogFile).Length);
        Assert.IsTrue(File.Exists(LogFile + ".old"));
    }

    [TestMethod]
    [DataRow("schedule", "hourly")]
    [DataRow("schedule", "daily", "--when-free-below", "50")]
    public void WrongArguments_ScheduleNothing(params string[] args)
    {
        Assert.AreEqual(ExitCode.WrongArguments, Run(args));

        Assert.IsNull(_scheduler.Installed);
    }

    [TestMethod]
    public void Json_DescribesTheSchedule()
    {
        Assert.AreEqual(ExitCode.Success, Run("schedule", "status", "--json"));
        Assert.IsFalse(ReadJson().GetProperty("active").GetBoolean());

        Assert.AreEqual(ExitCode.Success, Run("schedule", "weekly", "--when-free-below", "1GB", "--json"));

        var json = ReadJson();
        Assert.IsTrue(json.GetProperty("active").GetBoolean());
        Assert.AreEqual("weekly", json.GetProperty("frequency").GetString());
        Assert.AreEqual(1L << 30, json.GetProperty("whenFreeBelowBytes").GetInt64());
        Assert.AreEqual(LogFile, json.GetProperty("logFile").GetString());
    }

    [TestMethod]
    [DataRow("pkgsweep")]
    [DataRow("pkgsweep.cmd")]
    [DataRow("pkgsweep.exe")]
    public void Schedule_AnInstalledTool_SurvivesUpdates(string command)
    {
        var tools = Path.Combine(_root.Path, "home", ".dotnet", "tools");
        _executable = CreateFile(Path.Combine(tools, ".store", "pkgsweep", "1.0.0", "pkgsweep.any", "1.0.0", "tools", "any", "any", "pkgsweep"));
        var stable = CreateFile(Path.Combine(tools, command));

        Assert.AreEqual(ExitCode.Success, Run("schedule", "daily"));

        Assert.AreEqual(stable, _scheduler.Command!.Executable);
    }

    [TestMethod]
    public void Schedule_FromThePackageCache_AsksToInstallFirst()
    {
        _executable = CreateFile(Path.Combine(_root.Path, "home", ".nuget", "packages", "pkgsweep.any", "1.0.0", "tools", "any", "any", "pkgsweep"));

        Assert.AreEqual(ExitCode.Failed, Run("schedule", "daily"));

        Assert.IsNull(_scheduler.Installed);
        StringAssert.Contains(_error.ToString(), "dotnet tool install -g pkgsweep");
    }

    private static string CreateFile(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "");
        return file;
    }

    private string LogFile => Path.Combine(_root.Path, "schedule.log");

    private int Run(params string[] args)
    {
        _output.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        ScheduleContext schedule = new(() => _scheduler, _executable, Path.Combine(_root.Path, "schedule.json"), LogFile, _ => _freeSpace);
        return CliApp.Run(args, CliContexts.Create(_root.Path, Now, _output, _error) with { Schedule = schedule });
    }

    private JsonElement ReadJson() => JsonDocument.Parse(_output.ToString()).RootElement;

    private sealed class FakeScheduler : IScheduler
    {
        public string Name => "Fake Scheduler";

        public Frequency? Installed { get; private set; }

        public ScheduledCommand? Command { get; private set; }

        public bool Fails { get; set; }

        public void Install(Frequency frequency, ScheduledCommand command)
        {
            if (Fails)
            {
                throw new IOException("The scheduler refused.");
            }

            (Installed, Command) = (frequency, command);
        }

        public void Remove() => Installed = null;

        public bool IsInstalled() => Installed is not null;
    }
}
