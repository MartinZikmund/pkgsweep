using PkgSweep.Core.Projects;

namespace PkgSweep.Tests.Projects;

[TestClass]
public sealed class ProjectReaderTests
{
    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Recent = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Read_FindsThePackagesAndTheirVersions()
    {
        var obj = ProjectFiles.Write(_root.Path, Old, "moq/4.20.72", "serilog/4.1.0-dev-02302");

        AssertPackages(ProjectReader.Read(obj), new("moq", "4.20.72"), new("serilog", "4.1.0-dev-02302"));
    }

    [TestMethod]
    public void Read_UnderstandsWindowsPaths()
    {
        var obj = ProjectFiles.Write(_root.Path, Old);
        File.WriteAllText(Path.Combine(obj, "project.nuget.cache"), """{ "projectFilePath": "x", "expectedPackageFiles": ["D:\\Packages\\NuGet\\moq\\4.20.72\\moq.4.20.72.nupkg.sha512"] }""");

        AssertPackages(ProjectReader.Read(obj), new PackageKey("moq", "4.20.72"));
    }

    [TestMethod]
    public void Read_IncludesSdksAndToolsPinnedInParentFolders()
    {
        File.WriteAllText(Path.Combine(_root.Path, "global.json"), """
            {
              // Comments are allowed here.
              "sdk": { "version": "11.0.100" },
              "msbuild-sdks": { "Uno.Sdk": "6.5.31" },
            }
            """);
        Directory.CreateDirectory(Path.Combine(_root.Path, ".config"));
        File.WriteAllText(Path.Combine(_root.Path, ".config", "dotnet-tools.json"), """{ "version": 1, "isRoot": true, "tools": { "uno.check": { "version": "1.33.0", "commands": ["uno-check"] } } }""");
        var obj = ProjectFiles.Write(Path.Combine(_root.Path, "src", "App"), Old, "moq/4.20.72");

        AssertPackages(ProjectReader.Read(obj), new("moq", "4.20.72"), new("uno.sdk", "6.5.31"), new("uno.check", "1.33.0"));
    }

    [TestMethod]
    public void Read_UnderstandsFilesWithAByteOrderMark()
    {
        File.WriteAllText(Path.Combine(_root.Path, "global.json"), """{ "msbuild-sdks": { "Uno.Sdk": "6.5.31" } }""", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var obj = ProjectFiles.Write(Path.Combine(_root.Path, "App"), Old);

        AssertPackages(ProjectReader.Read(obj), new PackageKey("uno.sdk", "6.5.31"));
    }

    [TestMethod]
    [DataRow("""<Project Sdk="Microsoft.NET.Sdk;Uno.Sdk/6.5.31" />""")]
    [DataRow("""<Project><Sdk Name="Uno.Sdk" Version="6.5.31" /></Project>""")]
    [DataRow("""<Project><Import Project="Sdk.props" Sdk="Uno.Sdk" Version="6.5.31" /></Project>""")]
    public void Read_IncludesSdksPinnedInProjectFiles(string content)
    {
        var obj = ProjectFiles.Write(Path.Combine(_root.Path, "App"), Old);
        File.WriteAllText(Path.Combine(_root.Path, "App", "App.csproj"), content);
        AssertPackages(ProjectReader.Read(obj), new PackageKey("uno.sdk", "6.5.31"));

        File.WriteAllText(Path.Combine(_root.Path, "App", "App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_root.Path, "Directory.Build.props"), content);
        AssertPackages(ProjectReader.Read(obj), new PackageKey("uno.sdk", "6.5.31"));
    }

    [TestMethod]
    public void Read_FindsPinnedSdksOfProjectsThatBuildIntoAnArtifactsFolder()
    {
        var source = Directory.CreateDirectory(Path.Combine(_root.Path, "src")).FullName;
        File.WriteAllText(Path.Combine(source, "global.json"), """{ "msbuild-sdks": { "Uno.Sdk": "6.5.31" } }""");
        var obj = Directory.CreateDirectory(Path.Combine(_root.Path, "artifacts", "obj", "App")).FullName;
        ProjectFiles.WriteCache(obj, Path.Combine(source, "App", "App.csproj"), Old);

        AssertPackages(ProjectReader.Read(obj), new PackageKey("uno.sdk", "6.5.31"));
    }

    [TestMethod]
    [DataRow("App.csproj")]
    [DataRow("obj/project.assets.json")]
    [DataRow("obj/Debug/net11.0/App.dll")]
    public void Read_LastActiveIsTheNewestProjectOrBuildFile(string changed)
    {
        var obj = ProjectFiles.Write(_root.Path, Old, "moq/4.20.72");
        var file = Path.Combine(_root.Path, changed);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "content");
        File.SetLastWriteTimeUtc(file, Recent);

        Assert.AreEqual(new DateTimeOffset(Recent), ProjectReader.Read(obj).LastActive);
    }

    [TestMethod]
    public void Read_DamagedFileIsReportedAsUnreadable()
    {
        var obj = ProjectFiles.Write(_root.Path, Old, "moq/4.20.72");
        File.WriteAllText(Path.Combine(obj, "project.nuget.cache"), "{ oops");

        Assert.IsFalse(ProjectReader.Read(obj).IsReadable);
    }

    private static void AssertPackages(ProjectInfo project, params PackageKey[] expected)
    {
        // A global.json above the temp folder, for example in the home folder, applies to every test project.
        using TempFolder empty = new();
        var pinnedByThisComputer = ProjectReader.Read(ProjectFiles.Write(empty.Path, Old)).Packages;

        Assert.IsTrue(project.IsReadable);
        CollectionAssert.AreEquivalent(expected.Union(pinnedByThisComputer).ToArray(), project.Packages.ToArray());
    }
}
