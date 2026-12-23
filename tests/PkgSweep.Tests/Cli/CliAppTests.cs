using PkgSweep.Cli;
using PkgSweep.Core.NuGet;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliAppTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string _old = null!;
    private string _latest = null!;
    private string _staleDownload = null!;

    [TestInitialize]
    public void Initialize()
    {
        _old = PackageFiles.Write(Packages, "moq", "1.0.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365));
        _latest = PackageFiles.Write(Packages, "moq", "2.0.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365));
        var source = Directory.CreateDirectory(Path.Combine(_root.Path, "data", "NuGet", "v3-cache", "source"));
        _staleDownload = Path.Combine(source.FullName, "nupkg_moq.1.0.0.dat");
        File.WriteAllText(_staleDownload, "content");
        File.SetLastWriteTimeUtc(_staleDownload, Now.AddDays(-2));
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Clean_WithoutConfirmation_OnlyShowsWhatWouldGo()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean"));

        AssertNothingDeleted();
        StringAssert.Contains(_output.ToString(), "moq 1.0.0");
        Assert.DoesNotContain("moq 2.0.0", _output.ToString());
    }

    [TestMethod]
    public void Clean_Yes_DeletesOldVersionsAndStaleDownloads()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));

        Assert.IsFalse(Directory.Exists(_old));
        Assert.IsFalse(File.Exists(_staleDownload));
        Assert.IsTrue(Directory.Exists(_latest));
    }

    [TestMethod]
    public void Clean_KeepsPackagesABuildReadRecently_EvenWithoutARestore()
    {
        var built = PackageFiles.Write(Packages, "moq", "1.5.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365), libraryAccessed: Now.AddDays(-3));

        Run("clean", "--yes");

        Assert.IsTrue(Directory.Exists(built));
        Assert.IsFalse(Directory.Exists(_old));
    }

    [TestMethod]
    public void Clean_ShortensLongLists_UnlessAskedForEverything()
    {
        for (var i = 0; i < 25; i++)
        {
            PackageFiles.Write(Packages, "serilog", $"1.{i}.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365));
        }

        Run("clean");
        StringAssert.Contains(_output.ToString(), "and 5 more");

        _output.GetStringBuilder().Clear();
        Run("clean", "--all");
        for (var i = 0; i < 24; i++)
        {
            StringAssert.Contains(_output.ToString(), $"serilog 1.{i}.0");
        }

        AssertNothingDeleted();
    }

    [TestMethod]
    public void NoArguments_ShowsHelp()
    {
        Assert.AreEqual(ExitCode.Success, Run());

        StringAssert.Contains(_output.ToString(), "clean");
        Assert.AreEqual("", _error.ToString());
    }

    [TestMethod]
    [DataRow("y", true)]
    [DataRow("YES", true)]
    [DataRow("n", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void Clean_InATerminal_AsksFirst(string? answer, bool deletes)
    {
        Assert.AreEqual(ExitCode.Success, Run(["clean"], askUser: () => answer));

        Assert.AreEqual(deletes, !Directory.Exists(_old));
        Assert.AreEqual(deletes, !File.Exists(_staleDownload));
    }

    [TestMethod]
    public void Clean_Days_ChangesHowLongUnusedPackagesAreKept()
    {
        Run("clean", "--yes", "--days", "400");

        Assert.IsTrue(Directory.Exists(_old));
    }

    [TestMethod]
    [DataRow("clean", "--yes", "--days", "0")]
    [DataRow("clean", "--yes", "--days", "soon")]
    [DataRow("clean", "--yes", "--everything")]
    [DataRow("explode")]
    public void WrongArguments_DeleteNothing(params string[] args)
    {
        Assert.AreEqual(ExitCode.WrongArguments, Run(args));

        AssertNothingDeleted();
        Assert.AreNotEqual("", _error.ToString());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Clean_ReportsPackagesItCouldNotDelete()
    {
        using var open = File.OpenRead(Path.Combine(_old, "lib", "moq.dll"));

        Assert.AreEqual(ExitCode.Incomplete, Run("clean", "--yes"));

        StringAssert.Contains(_output.ToString(), "in use");
        Assert.IsTrue(Directory.Exists(_old));
    }

    [TestMethod]
    public void Clean_NothingToDo_IsSuccess()
    {
        Run("clean", "--yes");

        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));
    }

    [TestMethod]
    public void Clean_FinishesAnInterruptedCleanup_EvenWhenNothingElseCanGo()
    {
        Run("clean", "--yes");
        var leftover = PackageFiles.Write(Path.Combine(Packages, ".pkgsweep-trash"), "leftover", "1.0.0");

        _output.GetStringBuilder().Clear();
        Assert.AreEqual(ExitCode.Success, Run("clean"));
        StringAssert.Contains(_output.ToString(), "interrupted");
        Assert.IsTrue(Directory.Exists(leftover));

        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));
        Assert.IsFalse(Directory.Exists(leftover));
    }

    [TestMethod]
    public void Status_ShowsEachCacheAndDeletesNothing()
    {
        Assert.AreEqual(ExitCode.Success, Run("status"));

        AssertNothingDeleted();
        StringAssert.Contains(_output.ToString(), Packages);
        StringAssert.Contains(_output.ToString(), Path.Combine(_root.Path, "data", "NuGet", "v3-cache"));
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("clean")]
    public void WarnsWhenTheDriveDoesNotRecordAccessTimes(string command)
    {
        Run([command], accessTimesRecorded: true);
        Assert.DoesNotContain("access times", _output.ToString());

        Run([command], accessTimesRecorded: false);
        StringAssert.Contains(_output.ToString(), "access times");
    }

    private string Packages => Path.Combine(_root.Path, "home", ".nuget", "packages");

    private int Run(params string[] args) => Run(args, askUser: null);

    private int Run(string[] args, Func<string?>? askUser = null, bool accessTimesRecorded = true)
    {
        NuGetLocations locations = new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, "NuGet.Config"), Path.Combine(_root.Path, "data"));
        return CliApp.Run(args, new(locations, new FixedTime(), _output, _error, askUser, _ => accessTimesRecorded));
    }

    private void AssertNothingDeleted()
    {
        Assert.IsTrue(File.Exists(Path.Combine(_old, "lib", "moq.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(_latest, "lib", "moq.dll")));
        Assert.IsTrue(File.Exists(_staleDownload));
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
}
