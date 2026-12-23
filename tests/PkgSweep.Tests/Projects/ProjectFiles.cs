namespace PkgSweep.Tests.Projects;

/// <summary>Writes what a restored project looks like on disk.</summary>
internal static class ProjectFiles
{
    public static string Write(string folder, DateTime active, params string[] packages)
    {
        var obj = Directory.CreateDirectory(Path.Combine(folder, "obj")).FullName;
        var project = Path.Combine(folder, "App.csproj");
        File.WriteAllText(project, "<Project />");
        File.SetLastWriteTimeUtc(project, active);
        WriteCache(obj, project, active, packages);
        return obj;
    }

    /// <param name="packages">Written as "id/version".</param>
    public static void WriteCache(string obj, string project, DateTime active, params string[] packages)
    {
        var files = packages.Select(p => p.Split('/')).Select(p => $"\"/cache/{p[0]}/{p[1]}/{p[0]}.{p[1]}.nupkg.sha512\"");
        var cache = Path.Combine(obj, "project.nuget.cache");
        File.WriteAllText(cache, $$"""
            {
              "version": 2,
              "dgSpecHash": "abc=",
              "success": true,
              "projectFilePath": "{{project.Replace("\\", "\\\\")}}",
              "expectedPackageFiles": [{{string.Join(", ", files)}}],
              "logs": []
            }
            """);
        File.SetLastWriteTimeUtc(cache, active);
    }
}
