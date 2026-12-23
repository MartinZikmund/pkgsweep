using System.Text.Json;
using PkgSweep.Cli;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliProtectedTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string _local = null!;
    private string _downloadable = null!;

    [TestInitialize]
    public void Initialize()
    {
        _local = Write("mine", "1.0.0", daysUnused: 400, source: "/my/local/feed");
        Write("mine", "2.0.0", daysUnused: 400, source: "/my/local/feed");
        _downloadable = Write("moq", "1.0.0", daysUnused: 300);
        Write("moq", "2.0.0", daysUnused: 300);
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Clean_KeepsProtectedPackages()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes", "--all"));

        Assert.IsTrue(Directory.Exists(_local));
        Assert.IsFalse(Directory.Exists(_downloadable));
    }

    [TestMethod]
    public void Clean_IncludeProtected_DeletesOldOnesAndSaysSo()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes", "--include-protected"));

        Assert.IsFalse(Directory.Exists(_local));
        Assert.IsTrue(Directory.Exists(Path.Combine(Path.GetDirectoryName(_local)!, "2.0.0")), "The normal rules still apply.");
        StringAssert.Contains(_output.ToString(), "1 of them may not be downloadable again");
    }

    [TestMethod]
    public void Clean_IncludeProtected_StillNeedsAYes()
    {
        Run("clean", "--include-protected");

        Assert.IsTrue(Directory.Exists(_local));
    }

    [TestMethod]
    public void Clean_IncludeProtectedWithFree_DeletesThemLast()
    {
        Run("clean", "--yes", "--include-protected", "--free", "1B");

        Assert.IsTrue(Directory.Exists(_local));
        Assert.IsFalse(Directory.Exists(_downloadable));
    }

    [TestMethod]
    public void Json_MarksProtectedItems()
    {
        Run("clean", "--json", "--include-protected");

        var items = JsonDocument.Parse(_output.ToString()).RootElement.GetProperty("caches")[0].GetProperty("items").EnumerateArray().ToList();
        Assert.IsTrue(items.Single(i => i.GetProperty("name").GetString() == "mine").GetProperty("protected").GetBoolean());
        Assert.IsFalse(items.Single(i => i.GetProperty("name").GetString() == "moq").TryGetProperty("protected", out _));
    }

    [TestMethod]
    [DataRow("schedule", "daily", "--include-protected")]
    [DataRow("schedule", "run", "--include-protected")]
    public void Schedule_RefusesIt(params string[] args) => Assert.AreEqual(ExitCode.WrongArguments, Run(args));

    private string Write(string id, string version, int daysUnused, string? source = null)
    {
        var packages = Path.Combine(_root.Path, "home", ".nuget", "packages");
        var time = Now.AddDays(-daysUnused);
        return source is null
            ? PackageFiles.Write(packages, id, version, written: time, accessed: time)
            : PackageFiles.Write(packages, id, version, source, written: time, accessed: time);
    }

    private int Run(params string[] args) => CliApp.Run(args, CliContexts.Create(_root.Path, Now, _output, _error));
}
