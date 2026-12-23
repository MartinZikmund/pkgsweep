using PkgSweep.Cli;
using PkgSweep.Core.Projects;
using PkgSweep.Tests.NuGet;
using PkgSweep.Tests.Projects;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliProjectTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string[] _suggested = [];
    private string _needed = null!;
    private string _latest = null!;

    [TestInitialize]
    public void Initialize()
    {
        _needed = Package("1.0.0");
        _latest = Package("2.0.0");
        ProjectFiles.Write(Path.Combine(Code, "App"), Now.AddDays(-5), "moq/1.0.0");
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Clean_KeepsWhatActiveProjectsNeed_AndRemovesOtherVersions()
    {
        Assert.AreEqual(ExitCode.Success, Run("roots", "add", Code));
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));

        Assert.IsTrue(Directory.Exists(_needed));
        Assert.IsFalse(Directory.Exists(_latest));
    }

    [TestMethod]
    public void Clean_SaysWhichRuleRemovesAPackage()
    {
        PackageFiles.Write(Packages, "uno.check", "1.0.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365));
        PackageFiles.Write(Packages, "uno.check", "2.0.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365));
        Run("roots", "add", Code);

        Run("clean");

        StringAssert.Contains(_output.ToString(), "1 versions no active project needs");
        StringAssert.Contains(_output.ToString(), "1 old versions of packages no project mentions");
    }

    [TestMethod]
    [DataRow(3, true)]
    [DataRow(10, false)]
    public void Clean_KeepsPackagesABuildReadInTheLastWeek(int daysAgo, bool kept)
    {
        var built = PackageFiles.Write(Packages, "moq", "1.5.0", written: Now.AddDays(-365), accessed: Now.AddDays(-365), libraryAccessed: Now.AddDays(-daysAgo));
        Run("roots", "add", Code);

        Run("clean", "--yes");

        Assert.AreEqual(kept, Directory.Exists(built));
    }

    [TestMethod]
    [DataRow(9, false)]
    [DataRow(11, true)]
    public void Clean_WithoutAccessTimes_SearchesAgainUnlessItJustDid(int minutesLater, bool searches)
    {
        Run("roots", "add", Code);
        Run("roots", "scan");
        ProjectFiles.Write(Path.Combine(Code, "New"), Now, "moq/2.0.0");

        var later = CliContexts.Create(_root.Path, Now.AddMinutes(minutesLater), _output, _error, accessTimesRecorded: false);
        CliApp.Run(["clean", "--yes"], later);

        Assert.AreEqual(searches, Directory.Exists(_latest));
    }

    [TestMethod]
    public void Clean_WithoutRoots_ExplainsHowToAddThem()
    {
        Run("clean");
        StringAssert.Contains(_output.ToString(), "pkgsweep roots add");

        Run("roots", "add", Code);
        _output.GetStringBuilder().Clear();
        Run("clean");
        Assert.DoesNotContain("pkgsweep roots add", _output.ToString());
    }

    [TestMethod]
    [DataRow("", "code other")]
    [DataRow("y", "code other")]
    [DataRow("2", "other")]
    [DataRow("1, 2", "code other")]
    [DataRow("n", "")]
    [DataRow("7", "")]
    [DataRow(null, "")]
    public void Clean_FirstTimeInATerminal_OffersLikelyFolders(string? answer, string expected)
    {
        _suggested = [Code, Directory.CreateDirectory(Path.Combine(_root.Path, "other")).FullName];
        Queue<string?> answers = new([answer, "n"]);

        Run(["clean"], accessTimesRecorded: true, () => answers.Dequeue());

        Assert.AreEqual(expected, string.Join(' ', new ProjectStore(StoreFile).Load().Roots.Select(Path.GetFileName)));
    }

    [TestMethod]
    public void Clean_Unattended_OnlyMentionsLikelyFolders()
    {
        _suggested = [Code];

        Run("clean", "--yes");

        StringAssert.Contains(_output.ToString(), Code);
        Assert.IsEmpty(new ProjectStore(StoreFile).Load().Roots);
    }

    [TestMethod]
    public void Clean_WithADamagedProjectList_DeletesNothing()
    {
        Package("0.5.0");
        File.WriteAllText(StoreFile, "{ oops");

        Assert.AreEqual(ExitCode.Failed, Run("clean", "--yes"));

        Assert.HasCount(3, Directory.GetDirectories(Path.Combine(Packages, "moq")));
        StringAssert.Contains(_error.ToString(), StoreFile);
    }

    [TestMethod]
    public void Clean_SaysWhenARootIsUnavailable_AndStillKeepsWhatItNeeds()
    {
        Run("roots", "add", Code);
        Run("roots", "scan");
        Directory.Move(Code, Path.Combine(_root.Path, "unplugged"));

        Run("clean", "--yes");

        StringAssert.Contains(_output.ToString(), $"{Code} isn't available");
        Assert.IsTrue(Directory.Exists(_needed));
    }

    [TestMethod]
    public void RootsAdd_RefusesAFolderThatDoesNotExist()
    {
        Assert.AreEqual(ExitCode.Failed, Run("roots", "add", Path.Combine(_root.Path, "typo")));

        Assert.IsEmpty(new ProjectStore(StoreFile).Load().Roots);
        StringAssert.Contains(_error.ToString(), "typo");
    }

    [TestMethod]
    public void RootsRemove_ForgetsItsProjects()
    {
        Run("roots", "add", Code);
        Run("roots", "scan");

        Assert.AreEqual(ExitCode.Success, Run("roots", "remove", Code + Path.DirectorySeparatorChar));

        var list = new ProjectStore(StoreFile).Load();
        Assert.IsEmpty(list.Roots);
        Assert.IsEmpty(list.Projects);
        Assert.AreEqual(ExitCode.Failed, Run("roots", "remove", Code));
    }

    [TestMethod]
    public void RootsScanAndList_ShowTheProjects()
    {
        Run("roots", "add", Code);
        Run("roots", "scan");
        StringAssert.Contains(_output.ToString(), "Found 1 projects, 1 active in the last 30 days");

        _output.GetStringBuilder().Clear();
        Assert.AreEqual(ExitCode.Success, Run("roots", "list"));
        StringAssert.Contains(_output.ToString(), Code);
        StringAssert.Contains(_output.ToString(), "1 projects");
    }

    private string Packages => Path.Combine(_root.Path, "home", ".nuget", "packages");

    private string Code => Path.Combine(_root.Path, "code");

    private string StoreFile => Path.Combine(_root.Path, "projects.json");

    private string Package(string version) => PackageFiles.Write(Packages, "moq", version, written: Now.AddDays(-365), accessed: Now.AddDays(-365));

    private int Run(params string[] args) => Run(args, accessTimesRecorded: true);

    private int Run(string[] args, bool accessTimesRecorded, Func<string?>? askUser = null)
    {
        return CliApp.Run(args, CliContexts.Create(_root.Path, Now, _output, _error, accessTimesRecorded) with { AskUser = askUser, SuggestRoots = () => _suggested });
    }
}
