using System.Text.Json;
using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Tests.Npm;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.Cli;

/// <summary>What scripts and AI agents rely on.</summary>
[TestClass]
public sealed class CliAgentTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = Now.AddDays(-365);

    private readonly TempFolder _root = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string _package = null!;
    private string _download = null!;

    [TestInitialize]
    public void Initialize()
    {
        _package = Package("1.0.0");
        Package("2.0.0");
        _download = new NpmFiles(Path.Combine(_root.Path, "npm")).Write("old", Old).Content;
    }

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Status_Json_ListsEveryCache()
    {
        Directory.CreateDirectory(Path.Combine(_root.Path, "home", ".gradle", "caches"));

        Assert.AreEqual(ExitCode.Success, Run("status", "--json"));

        var json = ReadJson();
        Assert.AreEqual(1, json.GetProperty("version").GetInt32());
        Assert.IsFalse(json.GetProperty("worthCleaning").GetBoolean());
        Assert.IsFalse(json.GetProperty("knowsProjects").GetBoolean());
        Assert.IsGreaterThan(0, json.GetProperty("removableBytes").GetInt64());
        CollectionAssert.AreEqual(
            new[] { "nuget-packages", "npm", "gradle" },
            json.GetProperty("caches").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToArray());
        Assert.AreEqual(1, json.GetProperty("caches")[0].GetProperty("removableItems").GetInt32());
        Assert.IsGreaterThan(0, json.GetProperty("caches")[0].GetProperty("sizeBytes").GetInt64());
    }

    [TestMethod]
    public void Clean_Json_NeverAsksAndDeletesNothing()
    {
        Assert.AreEqual(ExitCode.Success, Run(["clean", "--json"], () => "y"));

        var json = ReadJson();
        Assert.IsFalse(json.GetProperty("deleted").GetBoolean());
        Assert.AreEqual(0, json.GetProperty("freedBytes").GetInt64());
        var item = json.GetProperty("caches")[0].GetProperty("items")[0];
        Assert.AreEqual("moq", item.GetProperty("name").GetString());
        Assert.AreEqual("1.0.0", item.GetProperty("version").GetString());
        Assert.AreEqual("old-version", item.GetProperty("reason").GetString());
        Assert.IsTrue(Directory.Exists(_package));
    }

    [TestMethod]
    public void Clean_JsonOnlyNpm_SaysNothingAboutProjects()
    {
        Run("clean", "--json", "--only", "npm");
        Assert.IsFalse(ReadJson().TryGetProperty("knowsProjects", out _));

        Run("clean", "--json", "--only", "nuget");
        Assert.IsFalse(ReadJson().GetProperty("knowsProjects").GetBoolean());
    }

    [TestMethod]
    [DataRow("status")]
    [DataRow("clean")]
    public void Json_ShowsWhatAnInterruptedCleanupLeft(string command)
    {
        Run(command, "--json");
        Assert.IsFalse(ReadJson().GetProperty("caches")[0].TryGetProperty("leftoverBytes", out _));

        PackageFiles.Write(Path.Combine(_root.Path, "home", ".nuget", "packages", ".pkgsweep-trash"), "leftover", "1.0.0");
        Run(command, "--json");
        Assert.IsGreaterThan(0, ReadJson().GetProperty("caches")[0].GetProperty("leftoverBytes").GetInt64());
    }

    [TestMethod]
    public void Clean_JsonYes_ReportsWhatWasFreed()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--json", "--yes"));

        var json = ReadJson();
        Assert.IsTrue(json.GetProperty("deleted").GetBoolean());
        Assert.AreEqual(json.GetProperty("removableBytes").GetInt64(), json.GetProperty("freedBytes").GetInt64());
        Assert.AreEqual(0, json.GetProperty("skippedItems").GetInt32());
        Assert.IsFalse(Directory.Exists(_package));

        Assert.AreEqual(ExitCode.Success, Run("clean", "--json", "--yes"));
        Assert.AreEqual(0, ReadJson().GetProperty("removableBytes").GetInt64());
    }

    [TestMethod]
    public void Clean_Json_ShortensLongLists_UnlessAskedForEverything()
    {
        for (var i = 0; i < 25; i++)
        {
            Package($"1.0.{i + 1}");
        }

        Run("clean", "--json");
        var cache = ReadJson().GetProperty("caches")[0];
        Assert.AreEqual(20, cache.GetProperty("items").GetArrayLength());
        Assert.AreEqual(26, cache.GetProperty("removableItems").GetInt32());

        Run("clean", "--json", "--all");
        Assert.AreEqual(26, ReadJson().GetProperty("caches")[0].GetProperty("items").GetArrayLength());
    }

    [TestMethod]
    public void Roots_Json_ListsFoldersAndSuggestions()
    {
        var code = Directory.CreateDirectory(Path.Combine(_root.Path, "code")).FullName;
        Run("roots", "list", "--json");
        CollectionAssert.AreEqual(new[] { "suggested" }, Strings(ReadJson(), "suggestedRoots"));

        Assert.AreEqual(ExitCode.Success, Run("roots", "add", code, "--json"));
        CollectionAssert.AreEqual(new[] { code }, Strings(ReadJson(), "roots"));
        Run("roots", "scan", "--json");
        Assert.AreEqual(0, ReadJson().GetProperty("projects").GetInt32());
        Assert.AreEqual(ExitCode.Success, Run("roots", "remove", code, "--json"));
        Assert.IsEmpty(Strings(ReadJson(), "roots"));
    }

    [TestMethod]
    [DataRow("clean", "--json", "--days", "0")]
    [DataRow("roots", "remove", "nope", "--json")]
    public void Json_ErrorsGoToTheErrorStream(params string[] args)
    {
        Assert.AreNotEqual(ExitCode.Success, Run(args));

        Assert.AreEqual("", _output.ToString());
        Assert.AreNotEqual("", _error.ToString());
    }

    [TestMethod]
    public void Clean_Free_StopsOnceEnoughIsFreed()
    {
        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes", "--free", "1B"));

        Assert.IsTrue(Directory.Exists(_package));
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(_root.Path, "npm"), "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    [DataRow("--yes", ExitCode.Incomplete)]
    [DataRow("--all", ExitCode.Success)]
    public void Clean_Free_SaysWhenThereIsNotEnough(string option, int expected)
    {
        Assert.AreEqual(expected, Run("clean", "--free", "1GB", option));

        StringAssert.Contains(_output.ToString(), "less than the 1.0 GB you asked for");
    }

    [TestMethod]
    [DataRow("lots")]
    [DataRow("20")]
    [DataRow("0GB")]
    [DataRow("-1GB")]
    public void Clean_Free_RefusesUnclearSizes(string size)
    {
        Assert.AreEqual(ExitCode.WrongArguments, Run("clean", "--yes", $"--free={size}"));

        Assert.IsTrue(Directory.Exists(_package) && File.Exists(_download));
    }

    [TestMethod]
    [DataRow("20GB", 20L << 30)]
    [DataRow("1.5 gb", 3L << 29)]
    [DataRow("500MB", 500L << 20)]
    [DataRow("2TB", 2L << 40)]
    [DataRow("7KB", 7L << 10)]
    [DataRow("7B", 7L)]
    public void ByteSize_UnderstandsSizes(string text, long expected)
    {
        Assert.IsTrue(ByteSize.TryParse(text, out var bytes));
        Assert.AreEqual(expected, bytes);
    }

    [TestMethod]
    public void Clean_WhileAnotherCleanupRuns_DeletesNothing()
    {
        using (File.Open(Path.Combine(_root.Path, "cleanup.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.AreEqual(ExitCode.Failed, Run("clean", "--yes"));
            StringAssert.Contains(_error.ToString(), "Another cleanup is running");
            Assert.IsTrue(Directory.Exists(_package));
            Assert.AreEqual(ExitCode.Success, Run("clean"));
        }

        Assert.AreEqual(ExitCode.Success, Run("clean", "--yes"));
        Assert.IsFalse(Directory.Exists(_package));
    }

    private string Package(string version) => PackageFiles.Write(Path.Combine(_root.Path, "home", ".nuget", "packages"), "moq", version, written: Old, accessed: Old);

    private int Run(params string[] args) => Run(args, askUser: null);

    private int Run(string[] args, Func<string?>? askUser)
    {
        _output.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        return CliApp.Run(args, CliContexts.Create(_root.Path, Now, _output, _error) with { AskUser = askUser, SuggestRoots = () => ["suggested"] });
    }

    private JsonElement ReadJson() => JsonDocument.Parse(_output.ToString()).RootElement;

    private static string?[] Strings(JsonElement json, string name) => [.. json.GetProperty(name).EnumerateArray().Select(e => e.GetString())];
}
