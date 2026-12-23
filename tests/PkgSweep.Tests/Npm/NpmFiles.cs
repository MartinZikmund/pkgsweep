using System.Security.Cryptography;
using System.Text;

namespace PkgSweep.Tests.Npm;

/// <summary>Writes an npm cache the way npm's cacache library does.</summary>
internal sealed class NpmFiles(string folder)
{
    public string Folder { get; } = folder;

    /// <returns>The index file and the content file.</returns>
    public (string Index, string Content) Write(string key, DateTime time, string? data = null)
    {
        var content = WriteContent(data ?? key, time);
        return (AddEntry(key, time, Integrity(data ?? key)), content);
    }

    /// <param name="integrity">Null marks the key as deleted.</param>
    public string AddEntry(string key, DateTime time, string? integrity, string? bucketOf = null)
    {
        var value = integrity is null ? "null" : $"\"{integrity}\"";
        var milliseconds = new DateTimeOffset(time).ToUnixTimeMilliseconds();
        var json = $$"""{"key":"{{key}}","integrity":{{value}},"time":{{milliseconds}},"size":5}""";
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(bucketOf ?? key)));
        var file = CreateParent(Path.Combine(Folder, "_cacache", "index-v5", hash[..2], hash[2..4], hash[4..]));
        File.AppendAllText(file, $"\n{Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(json)))}\t{json}");
        File.SetLastWriteTimeUtc(file, time);
        return file;
    }

    public string WriteContent(string data, DateTime written)
    {
        var hash = Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes(data)));
        var file = CreateParent(Path.Combine(Folder, "_cacache", "content-v2", "sha512", hash[..2], hash[2..4], hash[4..]));
        File.WriteAllText(file, data);
        File.SetLastWriteTimeUtc(file, written);
        return file;
    }

    public string WriteTool(string name, DateTime accessed)
    {
        var tool = Path.Combine(Folder, "_npx", name);
        foreach (var file in (string[])[Path.Combine(tool, "package.json"), Path.Combine(tool, "node_modules", "tool", "index.js")])
        {
            File.WriteAllText(CreateParent(file), "content");
            File.SetLastWriteTimeUtc(file, accessed);
            File.SetLastAccessTimeUtc(file, accessed);
        }

        return tool;
    }

    public static string Integrity(string data) => $"sha512-{Convert.ToBase64String(SHA512.HashData(Encoding.UTF8.GetBytes(data)))}";

    private static string CreateParent(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }
}
