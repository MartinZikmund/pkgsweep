using System.Collections.Concurrent;
using PkgSweep.Core;
using PkgSweep.Core.NuGet;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests;

[TestClass]
public sealed class PackageRemoverTests
{
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Remove_DeletesOnlyTheGivenVersions_AndReportsTheFreedSpace()
    {
        var removed = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        var kept = PackageFiles.Write(_root.Path, "moq", "2.0.0");
        var size = new DirectoryInfo(removed).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

        var result = PackageRemover.Remove(_root.Path, Scan("1.0.0"));

        Assert.IsFalse(Directory.Exists(removed));
        Assert.IsTrue(File.Exists(Path.Combine(kept, "lib", "moq.dll")));
        Assert.AreEqual(1, result.Removed);
        Assert.AreEqual(size, result.FreedBytes);
        Assert.IsEmpty(result.Skipped);
    }

    [TestMethod]
    public void Remove_LeavesNoEmptyFoldersOrTrashBehind()
    {
        PackageFiles.Write(_root.Path, "moq", "1.0.0");

        PackageRemover.Remove(_root.Path, Scan("1.0.0"));

        Assert.IsEmpty(Directory.GetFileSystemEntries(_root.Path));
    }

    [TestMethod]
    public void Remove_DeletesReadOnlyFiles()
    {
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        File.SetAttributes(Path.Combine(folder, "lib", "moq.dll"), FileAttributes.ReadOnly);

        Assert.AreEqual(1, PackageRemover.Remove(_root.Path, Scan("1.0.0")).Removed);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root.Path));
    }

    [TestMethod]
    public void Remove_SkipsPackagesUsedSinceTheScan()
    {
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        var scanned = Scan("1.0.0");
        File.SetLastWriteTimeUtc(Path.Combine(folder, ".nupkg.metadata"), new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = PackageRemover.Remove(_root.Path, scanned);

        Assert.AreEqual(SkipReason.UsedSinceScan, result.Skipped.Single().Reason);
        Assert.IsTrue(File.Exists(Path.Combine(folder, "lib", "moq.dll")));
    }

    [TestMethod]
    public void Remove_SkipsPackagesBuiltSinceTheScan()
    {
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        var scanned = Scan("1.0.0");
        File.SetLastAccessTimeUtc(Path.Combine(folder, "lib", "moq.dll"), new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = PackageRemover.Remove(_root.Path, scanned);

        Assert.AreEqual(SkipReason.UsedSinceScan, result.Skipped.Single().Reason);
        Assert.IsTrue(Directory.Exists(folder));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Remove_SkipsPackagesWithOpenFiles_AndLeavesThemComplete()
    {
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        var scanned = Scan("1.0.0");
        using (File.Open(Path.Combine(folder, "lib", "moq.dll"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var result = PackageRemover.Remove(_root.Path, scanned);

            Assert.AreEqual(SkipReason.InUse, result.Skipped.Single().Reason);
            Assert.AreEqual(0, result.Removed);
        }

        Assert.IsTrue(File.Exists(Path.Combine(folder, "lib", "moq.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(folder, ".nupkg.metadata")));
    }

    [TestMethod]
    public void Remove_StopsDeletingWhenTheDriveStaysSlow_AndTheNextRunFinishes()
    {
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        DriveGuard slowDrive = new(() => TimeSpan.FromSeconds(3), _ => { });

        var result = PackageRemover.Remove(_root.Path, Scan("1.0.0"), slowDrive);

        Assert.AreEqual(1, result.LeftInTrash);
        Assert.AreEqual(0, result.FreedBytes);
        Assert.IsFalse(Directory.Exists(folder));
        Assert.AreEqual(0, PackageRemover.Remove(_root.Path, []).LeftInTrash);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root.Path));
    }

    [TestMethod]
    public void Remove_ReportsWhatItFreesAlongTheWay()
    {
        PackageFiles.Write(_root.Path, "moq", "1.0.0");
        PackageFiles.Write(_root.Path, "serilog", "1.0.0");
        ConcurrentBag<long> reported = [];

        var result = PackageRemover.Remove(_root.Path, Scan("1.0.0"), reported.Add);

        Assert.HasCount(2, reported);
        Assert.AreEqual(result.FreedBytes, reported.Sum());
    }

    [TestMethod]
    public void Remove_KeepsEveryPackageItDidNotReach_WhenStopped()
    {
        for (var i = 0; i < 50; i++)
        {
            PackageFiles.Write(_root.Path, $"package{i}", "1.0.0");
        }

        using CancellationTokenSource stop = new();
        var result = PackageRemover.Remove(_root.Path, Scan("1.0.0"), _ => stop.Cancel(), stop.Token);

        Assert.IsGreaterThan(0, result.Removed);
        Assert.IsLessThan(50, result.Removed);
        Assert.HasCount(50 - result.Removed, GlobalPackagesFolder.Scan(_root.Path));
        Assert.AreEqual(0, result.LeftInTrash);
        Assert.IsEmpty(result.Skipped);
    }

    [TestMethod]
    public void Remove_FinishesAnInterruptedCleanup()
    {
        PackageFiles.Write(Path.Combine(_root.Path, Trash.FolderName), "leftover", "1.0.0");

        PackageRemover.Remove(_root.Path, []);

        Assert.IsEmpty(Directory.GetFileSystemEntries(_root.Path));
    }

    [TestMethod]
    public void Remove_NeverDeletesThroughLinks()
    {
        using TempFolder outside = new();
        var precious = Path.Combine(outside.Path, "precious.txt");
        File.WriteAllText(precious, "content");
        var folder = PackageFiles.Write(_root.Path, "moq", "1.0.0");
        FolderLink.Create(Path.Combine(folder, "link"), outside.Path);

        PackageRemover.Remove(_root.Path, Scan("1.0.0"));

        Assert.IsFalse(Directory.Exists(folder));
        Assert.IsTrue(File.Exists(precious));
    }

    [TestMethod]
    public void Remove_RefusesPackagesOutsideTheCache()
    {
        using TempFolder outside = new();
        PackageFiles.Write(outside.Path, "moq", "1.0.0");

        Assert.ThrowsExactly<ArgumentException>(() => PackageRemover.Remove(_root.Path, GlobalPackagesFolder.Scan(outside.Path)));
        Assert.HasCount(1, GlobalPackagesFolder.Scan(outside.Path));
    }

    private IEnumerable<CachedPackage> Scan(string version) =>
        GlobalPackagesFolder.Scan(_root.Path).Where(p => p.Version.ToString() == version).ToList();
}
