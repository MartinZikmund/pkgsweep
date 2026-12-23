using PkgSweep.Core.Projects;

namespace PkgSweep.Tests.Projects;

[TestClass]
public sealed class ProjectCatalogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Update_SearchesTheFirstTime()
    {
        var app = Project("App", "moq/1.0.0");

        var update = ProjectCatalog.Update(new([Code], null, []), Now, Week);

        Assert.IsTrue(update.Searched);
        Assert.AreEqual(Now, update.List.LastSearch);
        CollectionAssert.AreEqual(new[] { app }, Folders(update));
    }

    [TestMethod]
    public void Update_RechecksKnownProjects_AndSearchesForNewOnesOnlyWhenDue()
    {
        var app = Project("App", "moq/1.0.0");
        var first = ProjectCatalog.Update(new([Code], null, []), Now, Week).List;
        Project("App", "moq/2.0.0");
        var added = Project("New", "serilog/1.0.0");

        var soon = ProjectCatalog.Update(first, Now.AddDays(6), Week);
        Assert.IsFalse(soon.Searched);
        CollectionAssert.AreEqual(new[] { app }, Folders(soon));
        Assert.Contains(new PackageKey("moq", "2.0.0"), soon.List.Projects[0].Packages);
        Assert.AreEqual(Now, soon.List.LastSearch);

        var later = ProjectCatalog.Update(first, Now.AddDays(7), Week);
        CollectionAssert.AreEquivalent(new[] { app, added }, Folders(later));
    }

    [TestMethod]
    public void Update_ForgetsDeletedProjects()
    {
        var app = Project("App", "moq/1.0.0");
        var first = ProjectCatalog.Update(new([Code], null, []), Now, Week).List;
        Directory.Delete(app, recursive: true);

        Assert.IsEmpty(ProjectCatalog.Update(first, Now, Week).List.Projects);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(30)]
    public void Update_KeepsWhatItKnewAboutAnUnavailableRoot(int daysLater)
    {
        var app = Project("App", "moq/1.0.0");
        var first = ProjectCatalog.Update(new([Code], null, []), Now, Week).List;
        Directory.Move(Code, Path.Combine(_root.Path, "unplugged"));

        var update = ProjectCatalog.Update(first, Now.AddDays(daysLater), Week);

        CollectionAssert.AreEqual(new[] { Code }, update.UnavailableRoots.ToArray());
        CollectionAssert.AreEqual(new[] { app }, Folders(update));
        Assert.Contains(new PackageKey("moq", "1.0.0"), update.List.Projects[0].Packages);
    }

    [TestMethod]
    public void Store_LoadsWhatItSaved()
    {
        ProjectStore store = new(Path.Combine(_root.Path, "new folder", "projects.json"));
        Assert.IsEmpty(store.Load().Roots);
        ProjectInfo app = new("/code/App/obj", Now.AddDays(-1), new HashSet<PackageKey> { new("moq", "1.0.0"), new("serilog", "2.0.0") });
        ProjectInfo broken = new("/code/Broken/obj", Now.AddDays(-2), new HashSet<PackageKey> { new("moq", "1.0.0") }, IsReadable: false);

        store.Save(new(["/code"], Now, [app, broken]));
        var loaded = store.Load();

        CollectionAssert.AreEqual(new[] { "/code" }, loaded.Roots.ToArray());
        Assert.AreEqual(Now, loaded.LastSearch);
        Assert.HasCount(2, loaded.Projects);
        foreach (var (expected, actual) in new[] { app, broken }.Zip(loaded.Projects))
        {
            Assert.AreEqual(expected.ObjFolder, actual.ObjFolder);
            Assert.AreEqual(expected.LastActive, actual.LastActive);
            Assert.AreEqual(expected.IsReadable, actual.IsReadable);
            CollectionAssert.AreEquivalent(expected.Packages.ToArray(), actual.Packages.ToArray());
        }
    }

    [TestMethod]
    [DataRow("{ oops")]
    [DataRow("null")]
    [DataRow("""{ "version": 99, "roots": [], "packages": [], "projects": [] }""")]
    [DataRow("""{ "version": 1, "roots": [], "packages": [], "projects": [{ "obj": "/a", "lastActive": "2026-12-01T00:00:00+00:00", "isReadable": true, "packages": [5] }] }""")]
    public void Store_RefusesADamagedOrNewerFile(string content)
    {
        var file = Path.Combine(_root.Path, "projects.json");
        File.WriteAllText(file, content);

        var error = Assert.ThrowsExactly<InvalidDataException>(() => new ProjectStore(file).Load());

        StringAssert.Contains(error.Message, file);
    }

    private string Code => Path.Combine(_root.Path, "code");

    private string Project(string name, params string[] packages) => ProjectFiles.Write(Path.Combine(Code, name), Now.UtcDateTime, packages);

    private static string[] Folders(ProjectUpdate update) => [.. update.List.Projects.Select(p => p.ObjFolder)];
}
