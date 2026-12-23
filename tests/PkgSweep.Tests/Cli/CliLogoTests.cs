using PkgSweep.Cli;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class CliLogoTests
{
    private const string PartOfLogo = "/_/_/_/_/__|";

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly List<ConsoleColor?> _colors = [];

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void WithoutArguments_ShowsTheLogoAndHelp()
    {
        Assert.AreEqual(ExitCode.Success, Run(_colors.Add));

        var output = _output.ToString();
        StringAssert.Contains(output, PartOfLogo);
        Assert.IsGreaterThan(output.IndexOf(PartOfLogo, StringComparison.Ordinal), output.IndexOf("Usage:", StringComparison.Ordinal));
        Assert.IsGreaterThan(3, _colors.Distinct().Count());
        Assert.IsNull(_colors[^1], "The help text should have the normal color.");
    }

    [TestMethod]
    public void Logo_FitsEveryTerminal()
    {
        Run(_colors.Add);

        var logo = _output.ToString().Split("Description:")[0];
        Assert.IsTrue(logo.All(char.IsAscii));
        Assert.IsGreaterThan(40, Logo.Width);
        Assert.IsLessThan(80, Logo.Width);
        Assert.AreEqual(Logo.Width, logo.Split('\n').Max(line => line.TrimEnd('\r').Length));
    }

    [TestMethod]
    public void WithoutATerminal_ShowsOnlyHelp()
    {
        Run(setColor: null);

        StringAssert.Contains(_output.ToString(), "Usage:");
        Assert.DoesNotContain(PartOfLogo, _output.ToString());
    }

    [TestMethod]
    [DataRow("--help")]
    [DataRow("--version")]
    [DataRow("status")]
    [DataRow("status", "--json")]
    public void WithArguments_ShowsNoLogo(params string[] args)
    {
        Run(_colors.Add, args);

        Assert.DoesNotContain(PartOfLogo, _output.ToString());
        Assert.IsEmpty(_colors);
    }

    private int Run(Action<ConsoleColor?>? setColor, params string[] args) =>
        CliApp.Run(args, CliContexts.Create(_root.Path, DateTime.UtcNow, _output, _output) with { SetColor = setColor });
}
