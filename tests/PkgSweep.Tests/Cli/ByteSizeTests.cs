using PkgSweep.Cli;

namespace PkgSweep.Tests.Cli;

[TestClass]
public sealed class ByteSizeTests
{
    [TestMethod]
    [DataRow(0L, "0 B")]
    [DataRow(1023L, "1023 B")]
    [DataRow(1024L, "1.0 KB")]
    [DataRow(1_572_864L, "1.5 MB")]
    [DataRow(107_911_053_312L, "100.5 GB")]
    [DataRow(2_199_023_255_552L, "2.0 TB")]
    public void Format_UsesTheLargestFittingUnit(long bytes, string expected) => Assert.AreEqual(expected, ByteSize.Format(bytes));
}
