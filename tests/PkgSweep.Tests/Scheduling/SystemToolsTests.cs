using PkgSweep.Core.Scheduling;

namespace PkgSweep.Tests.Scheduling;

[TestClass]
public sealed class SystemToolsTests
{
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Run_ReturnsTheExitCodeAndOutput()
    {
        var (file, arguments) = OperatingSystem.IsWindows() ? ("cmd", new[] { "/c", "echo hello& exit 3" }) : ("sh", ["-c", "echo hello; exit 3"]);

        var result = SystemTools.Run(file, arguments);

        Assert.AreEqual(3, result.ExitCode);
        Assert.AreEqual("hello", result.Output.Trim());
    }

    [TestMethod]
    public void Run_ReportsAMissingProgram()
    {
        var result = SystemTools.Run("no-such-program");

        Assert.AreEqual(SystemTools.NotFound, result.ExitCode);
        StringAssert.Contains(result.Error, "no-such-program");
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Find_IgnoresRelativeFolders()
    {
        var tool = Path.Combine(_root.Path, "tool");
        File.WriteAllText(tool, "");
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _root.Path);

        Assert.IsNull(SystemTools.Find("tool", $":{relative}"));
        Assert.AreEqual(tool, SystemTools.Find("tool", $"{relative}:{_root.Path}"));
    }
}
