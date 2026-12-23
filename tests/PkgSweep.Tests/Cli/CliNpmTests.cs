using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Tests.Npm;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliNpmTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = Now.AddDays(-365);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string _package = null!;
    private string _download = null!;
    private string _tool = null!;

    [TestInitialize]
    public void Initialize()
    {
        var packages = Path.Combine(_root.Path, "home", ".nuget", "packages");
        _package = PackageFiles.Write(packages, "moq", "1.0.0", written: Old, accessed: Old);
        PackageFiles.Write(packages, "moq", "2.0.0", written: Old, accessed: Old);
        NpmFiles npm = new(Path.Combine(_root.Path, "npm"));
        _download = npm.Write("old", Old).Content;
        _tool = npm.WriteTool("0123456789abcdef", Old);
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Clean_Preview_ShowsTheNpmCacheAndDeletesNothing()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean"));

        StringAssert.Contains(_output.ToString(), $"npm cache  {Path.Combine(_root.Path, "npm")}");
        StringAssert.Contains(_output.ToString(), "1 npx tools not used recently");
        AssertExists(package: true, download: true, tool: true);
    }

    [TestMethod]
    [DataRow("nuget,npm", false, false)]
    [DataRow("NPM", true, false)]
    [DataRow("nuget", false, true)]
    public void Clean_Only_LimitsWhatIsDeleted(string only, bool packageStays, bool npmStays)
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes", "--only", only));

        AssertExists(packageStays, npmStays, npmStays);
    }

    [TestMethod]
    public void Clean_CleansEverythingByDefault()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));

        AssertExists(package: false, download: false, tool: false);
    }

    [TestMethod]
    public void Clean_OnlyWithAnUnknownName_DeletesNothing()
    {
        Assert.AreEqual(ExitCode.WrongArguments, Run("clean", "--yes", "--only", "npm,cargo"));

        StringAssert.Contains(_error.ToString(), "cargo");
        AssertExists(package: true, download: true, tool: true);
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("clean")]
    public void ExplainsWhyToolsStay_WhenTheDriveDoesNotRecordAccessTimes(string command)
    {
        Run([command], accessTimesRecorded: false);

        StringAssert.Contains(_output.ToString(), "1 npx tools stay");
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("clean")]
    public void SaysWhenItDoesNotKnowTheCacheFormat(string command)
    {
        Directory.CreateDirectory(Path.Combine(_root.Path, "npm", "_cacache", "index-v6"));

        Run(command);

        StringAssert.Contains(_output.ToString(), "newer cache format");
    }

    [TestMethod]
    public void Status_ShowsOtherCachesWithTheirSizeAndHowToCleanThem()
    {
        var gradle = Directory.CreateDirectory(Path.Combine(_root.Path, "home", ".gradle", "caches")).FullName;
        File.WriteAllBytes(Path.Combine(gradle, "file"), new byte[3 * 1024 * 1024]);
        Directory.CreateDirectory(Path.Combine(_root.Path, "home", "go", "pkg", "mod"));

        Assert.AreEqual(ExitCode.Success, Run("status"));

        StringAssert.Contains(_output.ToString(), $"Gradle  {gradle}");
        StringAssert.Contains(_output.ToString(), ByteSize.Format(3 * 1024 * 1024));
        StringAssert.Contains(_output.ToString(), "go clean -modcache");
        Assert.DoesNotContain("Maven", _output.ToString());
    }

    private int Run(params string[] args) => Run(args, accessTimesRecorded: true);

    private int Run(string[] args, bool accessTimesRecorded) =>
        CliApp.Run(args, CliContexts.Create(_root.Path, Now, _output, _error, accessTimesRecorded));

    private void AssertExists(bool package, bool download, bool tool)
    {
        Assert.AreEqual(package, Directory.Exists(_package));
        Assert.AreEqual(download, File.Exists(_download));
        Assert.AreEqual(tool, Directory.Exists(_tool));
    }
}
