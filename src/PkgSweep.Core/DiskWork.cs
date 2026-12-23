namespace PkgSweep.Core;

/// <summary>Runs disk work in parallel, but never so much that it overwhelms the drive.</summary>
internal static class DiskWork
{
    public const int MaxParallel = 8;

    public static void ForEach<T>(IEnumerable<T> items, Action<T> action, CancellationToken cancellationToken = default) =>
        Parallel.ForEach(items, new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = MaxParallel }, action);
}
