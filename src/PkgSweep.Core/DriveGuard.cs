using System.Diagnostics;

namespace PkgSweep.Core;

/// <summary>Pauses a cleanup while the drive is slow to respond, so other programs can keep working.</summary>
internal sealed class DriveGuard(Func<TimeSpan> measureWrite, Action<TimeSpan> sleep)
{
    private const int MaxPauses = 20;
    private static readonly TimeSpan SlowWrite = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);

    private readonly Lock _lock = new();
    private long? _lastCheck;
    private bool _gaveUp;

    public static DriveGuard For(string folder) => new(() => MeasureWrite(folder), Thread.Sleep);

    /// <summary>Returns false once the drive has been slow for so long that the cleanup should stop.</summary>
    public bool WaitUntilResponsive()
    {
        // Holding the lock while waiting pauses every worker, not just this one.
        lock (_lock)
        {
            if (_gaveUp)
            {
                return false;
            }

            if (_lastCheck is { } last && Stopwatch.GetElapsedTime(last) < CheckInterval)
            {
                return true;
            }

            for (var pauses = 0; measureWrite() > SlowWrite; pauses++)
            {
                if (pauses == MaxPauses)
                {
                    _gaveUp = true;
                    return false;
                }

                sleep(Pause);
            }

            _lastCheck = Stopwatch.GetTimestamp();
            return true;
        }
    }

    private static TimeSpan MeasureWrite(string folder)
    {
        var probe = Path.Combine(folder, $".pkgsweep-{Guid.NewGuid():N}");
        var start = Stopwatch.GetTimestamp();
        try
        {
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Even a failed write shows how fast the drive answers.
        }

        return Stopwatch.GetElapsedTime(start);
    }
}
