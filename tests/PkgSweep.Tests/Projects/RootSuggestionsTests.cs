using PkgSweep.Core.Projects;

namespace PkgSweep.Tests.Projects;

[TestClass]
public sealed class RootSuggestionsTests
{
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Suggest_CombinesProjectsIntoTheirTopFolders_MostUsedFirst()
    {
        var other = Folder("home", "other", "c");
        var solution = File(Folder("home", "dev", "a", "src"), "a.sln");
        var folder = Folder("home", "dev", "b");

        CollectionAssert.AreEqual(new[] { Path.Combine(Home, "dev"), Path.Combine(Home, "other") }, Suggest(other, solution, folder));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Suggest_WritesDriveLettersInUppercase()
    {
        // VS Code stores them in lowercase.
        var project = Folder("home", "dev", "a");

        CollectionAssert.AreEqual(new[] { char.ToUpperInvariant(Home[0]) + Home[1..] + @"\dev" }, Suggest(char.ToLowerInvariant(project[0]) + project[1..]));
    }

    [TestMethod]
    public void Suggest_NeverSuggestsAWholeDriveOrHomeFolder() =>
        Assert.IsEmpty(Suggest(File(Folder("home"), "a.sln"), Path.GetPathRoot(_root.Path)!));

    [TestMethod]
    public void Suggest_SkipsMissingAndTemporaryProjects() =>
        Assert.IsEmpty(Suggest(Path.Combine(Home, "deleted", "a"), Folder("home", "temp", "a"), @"\\server\share\a", ""));

    [TestMethod]
    public void Suggest_IncludesWorktreesOutsideTheRepo()
    {
        var repo = Folder("home", "dev", "app");
        var worktree = Folder("home", "trees", "app-fix");
        File(Folder("home", "dev", "app", ".git", "worktrees", "app-fix"), "gitdir", Path.Combine(worktree, ".git") + "\n");

        CollectionAssert.AreEquivalent(new[] { Path.Combine(Home, "dev"), Path.Combine(Home, "trees") }, Suggest(Folder("home", "dev", "app", "src")));
        Assert.IsTrue(Directory.Exists(repo));
    }

    [TestMethod]
    public void RecentProjects_ReadsVisualStudio()
    {
        File(Folder("local", "Microsoft", "VisualStudio", "18.0_abc"), "ApplicationPrivateSettings.xml", """
            <content><indexed><collection name="CodeContainers.Offline">
              <value name="value">[{"Key":"D:\\Work\\App","Value":{"LocalProperties":{"FullPath":"D:\\Work\\App\\App.slnx","Type":0},"IsFavorite":false}}]</value>
            </collection><collection name="Other"><value name="value">text</value></collection></indexed></content>
            """);

        CollectionAssert.AreEqual(new[] { @"D:\Work\App\App.slnx" }, Recent());
    }

    [TestMethod]
    [DataRow("Code")]
    [DataRow("Cursor")]
    public void RecentProjects_ReadsVisualStudioCode(string product)
    {
        var path = Path.Combine(_root.Path, "my code", "app");
        var encoded = path.Replace('\\', '/').Replace(":", "%3A").Replace(" ", "%20");
        File(Folder("roaming", product, "User", "workspaceStorage", "1"), "workspace.json", $$"""{ "folder": "file://{{(encoded.StartsWith('/') ? "" : "/")}}{{encoded}}" }""");
        File(Folder("roaming", product, "User", "workspaceStorage", "2"), "workspace.json", """{ "folder": "vscode-remote://ssh-remote/home/me/app" }""");

        CollectionAssert.AreEqual(new[] { path }, Recent().Select(Path.GetFullPath).ToArray());
    }

    [TestMethod]
    public void RecentProjects_ReadsRider()
    {
        File(Folder("roaming", "JetBrains", "Rider2026.3", "options"), "recentSolutions.xml", """
            <application><component name="RiderRecentProjectsManager"><option name="additionalInfo"><map>
              <entry key="$USER_HOME$/dev/App/App.sln"><value><RecentProjectMetaInfo /></value></entry>
            </map></option></component></application>
            """);

        CollectionAssert.AreEqual(new[] { Home + "/dev/App/App.sln" }, Recent());
    }

    [TestMethod]
    public void RecentProjects_IgnoresDamagedFiles()
    {
        File(Folder("local", "Microsoft", "VisualStudio", "18.0_abc"), "ApplicationPrivateSettings.xml", "<oops");
        File(Folder("roaming", "Code", "User", "workspaceStorage", "1"), "workspace.json", "{ oops");
        File(Folder("roaming", "Code", "User", "workspaceStorage", "2"), "workspace.json", """{ "folder": 5 }""");

        Assert.IsEmpty(Recent());
    }

    private string Home => Path.Combine(_root.Path, "home");

    private string[] Recent() => [.. new RecentProjects(Home, Path.Combine(_root.Path, "roaming"), Path.Combine(_root.Path, "local")).Read()];

    private string[] Suggest(params string[] recent) => [.. RootSuggestions.Suggest(recent, tooBroad: [Home], temporary: [Path.Combine(Home, "temp")])];

    private string Folder(params string[] parts) => Directory.CreateDirectory(Path.Combine([_root.Path, .. parts])).FullName;

    private static string File(string folder, string name, string content = "")
    {
        var file = Path.Combine(folder, name);
        System.IO.File.WriteAllText(file, content);
        return file;
    }
}
