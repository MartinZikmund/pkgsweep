using PkgSweep.Core;

namespace PkgSweep.Tests;

[TestClass]
public sealed class AccessTimesTests
{
    [TestMethod]
    public void AreRecorded_MatchesWhatTheDriveDoes_AndLeavesNothingBehind()
    {
        using TempFolder folder = new();
        var file = Path.Combine(folder.Path, "file.txt");
        File.WriteAllText(file, "content");
        DateTime old = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Like a real package: written once, last read some time later.
        File.SetLastWriteTimeUtc(file, old.AddDays(-1));
        File.SetLastAccessTimeUtc(file, old);
        File.ReadAllText(file);
        var driveRecordsAccess = File.GetLastAccessTimeUtc(file) != old;

        Assert.AreEqual(driveRecordsAccess, AccessTimes.AreRecorded(folder.Path));
        CollectionAssert.AreEqual(new[] { file }, Directory.GetFileSystemEntries(folder.Path));
    }
}
