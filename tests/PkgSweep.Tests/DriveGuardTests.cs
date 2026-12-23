using PkgSweep.Core;

namespace PkgSweep.Tests;

[TestClass]
public sealed class DriveGuardTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(3);
    private readonly List<TimeSpan> _pauses = [];

    [TestMethod]
    public void WaitUntilResponsive_DoesNotPauseAFastDrive()
    {
        Assert.IsTrue(Guard(Fast).WaitUntilResponsive());

        Assert.IsEmpty(_pauses);
    }

    [TestMethod]
    public void WaitUntilResponsive_PausesUntilTheDriveRecovers()
    {
        Assert.IsTrue(Guard(Slow, Slow, Fast).WaitUntilResponsive());

        Assert.HasCount(2, _pauses);
    }

    [TestMethod]
    public void WaitUntilResponsive_GivesUpOnADriveThatStaysSlow_AndStaysGivenUp()
    {
        var guard = Guard(Slow);

        Assert.IsFalse(guard.WaitUntilResponsive());
        var pausesBefore = _pauses.Count;
        Assert.IsFalse(guard.WaitUntilResponsive());

        Assert.AreEqual(pausesBefore, _pauses.Count);
        Assert.IsLessThan(TimeSpan.FromMinutes(2), _pauses.Aggregate(TimeSpan.Zero, (sum, pause) => sum + pause));
    }

    [TestMethod]
    public void For_LeavesNothingInTheFolder()
    {
        using TempFolder folder = new();

        Assert.IsTrue(DriveGuard.For(folder.Path).WaitUntilResponsive());

        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path));
    }

    // Repeats the last value once it runs out.
    private DriveGuard Guard(params TimeSpan[] writes)
    {
        var next = 0;
        return new(() => writes[Math.Min(next++, writes.Length - 1)], _pauses.Add);
    }
}
