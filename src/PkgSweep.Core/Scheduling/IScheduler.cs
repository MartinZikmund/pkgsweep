namespace PkgSweep.Core.Scheduling;

public enum Frequency
{
    Daily,
    Weekly,
    Monthly,
}

/// <param name="Arguments">Plain words that need no quoting.</param>
public sealed record ScheduledCommand(string Executable, IReadOnlyList<string> Arguments);

/// <summary>Runs a command regularly at noon with the scheduler that comes with the system, as the current user.</summary>
public interface IScheduler
{
    string Name { get; }

    /// <summary>Replaces an earlier schedule.</summary>
    void Install(Frequency frequency, ScheduledCommand command);

    /// <summary>Does nothing when there is no schedule.</summary>
    void Remove();

    bool IsInstalled();
}
