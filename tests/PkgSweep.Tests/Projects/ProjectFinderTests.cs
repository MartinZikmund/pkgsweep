using PkgSweep.Core.Projects;

namespace PkgSweep.Tests.Projects;

[TestClass]
public sealed class ProjectFinderTests
{
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Find_FindsRestoredProjectsAtAnyDepth()
    {
        var app = Project("App");
        var library = Project("repo", "src", "Library");

        AssertFound(app, library);
    }

    [TestMethod]
    public void Find_FindsProjectsThatShareOneArtifactsFolder()
    {
        var obj = Directory.CreateDirectory(Path.Combine(_root.Path, "artifacts", "obj", "App")).FullName;
        ProjectFiles.WriteCache(obj, "App.csproj", DateTime.UtcNow);

        AssertFound(obj);
    }

    [TestMethod]
    [DataRow(".git")]
    [DataRow("node_modules")]
    [DataRow("bin")]
    public void Find_SkipsFoldersThatNeverHoldProjects(string folder)
    {
        Project(folder, "App");

        AssertFound();
    }

    [TestMethod]
    public void Find_DoesNotFollowLinks()
    {
        using TempFolder outside = new();
        ProjectFiles.Write(Path.Combine(outside.Path, "App"), DateTime.UtcNow);
        FolderLink.Create(Path.Combine(_root.Path, "link"), outside.Path);

        AssertFound();
    }

    [TestMethod]
    public void Find_OverlappingRootsListEachProjectOnce()
    {
        var app = Project("repo", "App");

        var result = ProjectFinder.Find([_root.Path, Path.Combine(_root.Path, "repo")]);

        CollectionAssert.AreEqual(new[] { app }, result.ObjFolders.ToArray());
    }

    [TestMethod]
    public void Find_ReportsRootsThatAreNotThere()
    {
        var unplugged = Path.Combine(_root.Path, "unplugged");
        var app = Project("App");

        var result = ProjectFinder.Find([Path.Combine(_root.Path, "App"), unplugged]);

        CollectionAssert.AreEqual(new[] { app }, result.ObjFolders.ToArray());
        CollectionAssert.AreEqual(new[] { unplugged }, result.UnavailableRoots.ToArray());
    }

    private string Project(params string[] parts) => ProjectFiles.Write(Path.Combine([_root.Path, .. parts]), DateTime.UtcNow);

    private void AssertFound(params string[] expected) =>
        CollectionAssert.AreEquivalent(expected, ProjectFinder.Find([_root.Path]).ObjFolders.ToArray());
}
