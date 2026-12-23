using System.Diagnostics;

namespace PkgSweep.Tests;

internal static class FolderLink
{
    // Windows needs admin rights for symbolic links, but not for junctions.
    public static void Create(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true })!;
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
    }
}
