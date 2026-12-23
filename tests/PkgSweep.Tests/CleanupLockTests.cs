using PkgSweep.Core;

namespace PkgSweep.Tests;

[TestClass]
public sealed class CleanupLockTests
{
    [TestMethod]
    public void TryTake_AllowsOnlyOneCleanupAtATime()
    {
        using TempFolder root = new();
        var file = Path.Combine(root.Path, "new", "cleanup.lock");

        using (var first = CleanupLock.TryTake(file))
        {
            Assert.IsNotNull(first);
            Assert.IsNull(CleanupLock.TryTake(file));
        }

        using var next = CleanupLock.TryTake(file);
        Assert.IsNotNull(next);
    }
}
