using PkgSweep.Core;

namespace PkgSweep.Tests;

[TestClass]
public sealed class DiskWorkTests
{
    // .NET keeps adding threads while the others wait for the disk. Without a limit, that grew to hundreds of threads.
    [TestMethod]
    public void ForEach_NeverRunsMoreThanEightAtOnce_EvenWhenTheDiskIsSlow()
    {
        var running = 0;
        var peak = 0;
        var done = 0;

        DiskWork.ForEach(Enumerable.Range(0, 200), _ =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref peak, now);
            Thread.Sleep(20);
            Interlocked.Decrement(ref running);
            Interlocked.Increment(ref done);
        });

        Assert.AreEqual(200, done);
        Assert.IsLessThanOrEqualTo(8, peak);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }
}
