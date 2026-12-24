using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PkgSweep.Core;
using PkgSweep.Core.Projects;

namespace PkgSweep.App.ViewModels;

public enum CleanupState
{
    Scanning,
    Ready,
    Cleaning,
    Failed,
}

public enum NoticeKind
{
    Success,
    Warning,
    Error,
}

public sealed record Notice(NoticeKind Kind, string Title, string Text);

/// <summary>Asks the user before anything is deleted.</summary>
public sealed record ConfirmRequest(long Bytes, IReadOnlyList<string> Groups)
{
    public string SizeText => ByteSize.Format(Bytes);
}

public enum SegmentKind
{
    Freed,
    CanGo,
    NuGet,
    Npm,
    Other,
}

/// <summary>One part of the storage bar.</summary>
public sealed record StorageSegment(SegmentKind Kind, long Bytes)
{
    public string Name => Kind switch
    {
        SegmentKind.Freed => "Freed",
        SegmentKind.CanGo => "Can go",
        SegmentKind.NuGet => "NuGet",
        SegmentKind.Npm => "npm",
        _ => "Other tools",
    };

    public string SizeText => ByteSize.Format(Bytes);
}

public sealed record OtherCacheItem(string Name, string Folder, string HowToClean, long Bytes)
{
    public string SizeText => ByteSize.Format(Bytes);
}

/// <param name="confirm">Asks the user whether to delete. Nothing is deleted without a yes.</param>
public sealed partial class CleanupViewModel(AppServices services, Func<ConfirmRequest, Task<bool>> confirm) : ObservableObject
{
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>An older preview may miss projects that need a package by now.</summary>
    private static readonly TimeSpan MaxPreviewAge = CleanupPlanner.SearchIntervalWithoutAccessTimes;

    private readonly HashSet<GroupKind> _deselected = [];
    private CleanupPlan? _plan;
    private DateTimeOffset _planTime;
    private CacheSizes? _sizes;
    private (long NuGet, long Npm) _selected;
    private CancellationTokenSource _scan = new();
    private Task _scanTask = Task.CompletedTask;
    private Task _measureTask = Task.CompletedTask;
    private CancellationTokenSource? _cleanup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScanning), nameof(IsCleaning), nameof(IsReady), nameof(IsBusy), nameof(IsNothingToClean), nameof(Headline), nameof(Subline))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand), nameof(RefreshCommand), nameof(StopCommand))]
    public partial CleanupState State { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(Subline))]
    public partial bool IsMeasuring { get; private set; }

    /// <summary>What the scan is doing right now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subline))]
    public partial string Activity { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNothingToClean))]
    public partial IReadOnlyList<CleanupGroup> Groups { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthers))]
    public partial IReadOnlyList<OtherCacheItem> Others { get; private set; } = [];

    /// <summary>Empty until all caches are measured. A new scan keeps the old sizes until it has new ones.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalBytes), nameof(Subline), nameof(HasSegments))]
    public partial IReadOnlyList<StorageSegment> Segments { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Headline), nameof(CleanText))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    public partial long SelectedBytes { get; private set; }

    /// <summary>How much the current or last cleanup freed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Headline))]
    public partial long FreedBytes { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial Notice? Notice { get; private set; }

    /// <summary>Whether pkgsweep doesn't know any project folder yet.</summary>
    [ObservableProperty]
    public partial bool NeedsProjects { get; private set; }

    /// <summary>What stays and why, or what makes the preview less precise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<string> Notes { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subline))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    public partial bool IsStopping { get; private set; }

    public bool IsScanning => State == CleanupState.Scanning;

    public bool IsCleaning => State == CleanupState.Cleaning;

    public bool IsReady => State == CleanupState.Ready;

    public bool IsBusy => IsScanning || IsMeasuring || IsCleaning;

    public bool IsNothingToClean => IsReady && Groups.Count == 0;

    public bool HasNotice => Notice is not null;

    public bool HasNotes => Notes.Count > 0;

    public bool HasOthers => Others.Count > 0;

    public bool HasSegments => Segments.Count > 0;

    public long TotalBytes => Segments.Sum(s => s.Bytes);

    public string CleanText => SelectedBytes == 0 ? "Clean" : $"Clean {ByteSize.Format(SelectedBytes)}";

    public string Headline => State switch
    {
        CleanupState.Scanning => "Looking for what can go",
        CleanupState.Cleaning => $"{ByteSize.Format(FreedBytes)} freed",
        CleanupState.Failed => "Can't check the caches",
        _ when Groups.Count == 0 => "Nothing to clean",
        _ when SelectedBytes == 0 => "Nothing selected",
        _ => $"{ByteSize.Format(SelectedBytes)} can go",
    };

    public string Subline => State switch
    {
        CleanupState.Scanning => Activity,
        CleanupState.Cleaning when IsStopping => "Finishing the packages in progress. The rest stays in the cache.",
        CleanupState.Cleaning => "You can keep working. Packages in use are skipped.",
        CleanupState.Failed => "",
        _ when IsMeasuring => "Measuring the caches",
        _ when _sizes is null => "",
        _ => $"Your package caches take up {ByteSize.Format(TotalBytes)}.",
    };

    /// <summary>Raised after each scan, because it also finds projects.</summary>
    public event Action<ProjectList>? ProjectsUpdated;

    [RelayCommand(CanExecute = nameof(CanRefresh), AllowConcurrentExecutions = true)]
    public async Task RefreshAsync()
    {
        if (State == CleanupState.Cleaning)
        {
            // A cleanup ends with a new scan anyway.
            return;
        }

        await StopScanAsync();
        Notice = null;
        await ScanAsync();
        await _measureTask;
    }

    /// <summary>Waits until no scan uses the project list, so it's safe to change.</summary>
    public async Task StopScanAsync()
    {
        await _scan.CancelAsync();
        await _scanTask;
        await _measureTask;
    }

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        if (services.Time.GetUtcNow() - _planTime > MaxPreviewAge)
        {
            await StopScanAsync();
            Notice = null;
            await ScanAsync();
            if (!CanClean())
            {
                return;
            }
        }

        if (_plan is null || !await confirm(new(SelectedBytes, [.. Groups.Where(g => g.IsSelected).Select(g => g.Title)])) || !CanClean())
        {
            return;
        }

        await StopScanAsync();
        Notice = await DeleteAsync(CleanupGroup.Select(_plan, Groups));
        await ScanAsync();
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        IsStopping = true;
        _cleanup?.Cancel();
    }

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    private bool CanRefresh() => State != CleanupState.Cleaning;

    private bool CanClean() => State == CleanupState.Ready && SelectedBytes > 0;

    private bool CanStop() => State == CleanupState.Cleaning && !IsStopping;

    private Task ScanAsync()
    {
        _scan = new();
        return _scanTask = ScanAsync(_scan.Token);
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        State = CleanupState.Scanning;
        Activity = "Checking your projects";
        try
        {
            Progress<string> activity = new(text => Activity = text);
            var scan = await Task.Run(() => Scan(activity, cancellationToken), cancellationToken);
            _plan = scan.Plan;
            _planTime = services.Time.GetUtcNow();
            _sizes = null;
            NeedsProjects = scan.Projects.Roots.Count == 0;
            Notes = scan.Notes;
            ShowGroups(CleanupGroup.Create(scan.Plan));
            State = CleanupState.Ready;
            ProjectsUpdated?.Invoke(scan.Projects);

            // Measuring everything takes longer than finding what can go, so it doesn't hold up the preview.
            _measureTask = MeasureAsync(scan.Plan, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // A newer scan or a cleanup takes over.
        }
        catch (Exception e) when (Errors.IsExpected(e))
        {
            Fail(e);
        }
    }

    private async Task MeasureAsync(CleanupPlan plan, CancellationToken cancellationToken)
    {
        IsMeasuring = true;
        try
        {
            _sizes = await Task.Run(() => Measure(plan, cancellationToken), cancellationToken);
            Others = _sizes.Others;
            UpdateSelection();
        }
        catch (Exception e) when (e is OperationCanceledException || Errors.IsExpected(e))
        {
            // The sizes are only for information, so the cleanup works without them.
        }
        finally
        {
            IsMeasuring = false;
        }
    }

    private void Fail(Exception e)
    {
        _plan = null;
        _sizes = null;
        Segments = [];
        ShowGroups([]);
        Notice = new(NoticeKind.Error, "Something went wrong", Errors.GetMessage(e));
        State = CleanupState.Failed;
    }

    private ScanResult Scan(IProgress<string> activity, CancellationToken cancellationToken)
    {
        var update = services.Planner.UpdateProjects(
            services.Planner.SearchIntervalBeforeCleanup,
            () => activity.Report("Searching for projects. This can take a minute."),
            cancellationToken);
        activity.Report("Comparing the caches with what your projects need");
        var plan = services.Planner.Create(update.List.Projects, new(), cancellationToken);
        return new(plan, update.List, [.. DescribeNotes(plan, update)]);
    }

    private IEnumerable<string> DescribeNotes(CleanupPlan plan, ProjectUpdate update)
    {
        foreach (var root in update.UnavailableRoots)
        {
            yield return $"{root} isn't available, so pkgsweep uses what it knew about the projects there.";
        }

        var activeSince = services.Time.GetUtcNow() - CleanupPlanner.DefaultActiveWithin;
        foreach (var project in update.List.Projects.Where(p => !p.IsReadable && p.LastActive >= activeSince))
        {
            yield return $"Can't read {project.ObjFolder}, so the latest version of every package stays to be safe.";
        }

        if (plan.NuGet.Packages.Sum(p => p.ProtectedCount) is > 0 and var protectedCount)
        {
            yield return $"{CleanupGroup.Count(protectedCount, "NuGet package version")} always stay, because they may not be downloadable again.";
        }

        if (plan.Npm.Sum(n => n.UncheckedTools) is > 0 and var tools)
        {
            yield return $"{CleanupGroup.Count(tools, "npx tool")} stay, because this drive doesn't record when they were last used.";
        }

        if (plan.Npm.Any(n => !n.IsKnownFormat))
        {
            yield return "npm uses a newer cache format that pkgsweep doesn't know yet, so its downloads stay.";
        }

        foreach (var packages in plan.NuGet.Packages.Where(p => !services.AreAccessTimesRecorded(p.Folder)))
        {
            yield return $"The drive of {packages.Folder} doesn't record when files are used, so pkgsweep goes by when a package was installed.";
        }
    }

    private CacheSizes Measure(CleanupPlan plan, CancellationToken cancellationToken)
    {
        return new(
            plan.NuGet.Packages.Select(p => p.Folder).Concat(plan.NuGet.HttpCaches.Select(c => c.Folder)).Sum(MeasureFolder),
            plan.Npm.Sum(n => MeasureFolder(n.Folder)),
            [.. services.Others.Find().Select(o => new OtherCacheItem(o.Name, o.Folder, o.HowToClean, MeasureFolder(o.Folder))).Where(o => o.Bytes > 0).OrderByDescending(o => o.Bytes)]);

        long MeasureFolder(string folder) => FolderStats.MeasureSizeInParallel(folder, cancellationToken);
    }

    private void ShowGroups(IReadOnlyList<CleanupGroup> groups)
    {
        foreach (var group in groups)
        {
            group.IsSelected = !group.CanDeselect || !_deselected.Contains(group.Kind);
            group.PropertyChanged += (_, _) =>
            {
                _ = group.IsSelected ? _deselected.Remove(group.Kind) : _deselected.Add(group.Kind);
                UpdateSelection();
            };
        }

        Groups = groups;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        SelectedBytes = Groups.Where(g => g.IsSelected).Sum(g => g.Bytes);
        if (_plan is not null)
        {
            var selected = CleanupGroup.Select(_plan, Groups);
            _selected = (selected.NuGet.RemovableBytes, selected.Npm.Sum(n => n.RemovableBytes));
        }

        UpdateSegments(freed: 0);
    }

    /// <summary>Keeps the total during a cleanup, so the bar shows how the part that can go shrinks.</summary>
    private void UpdateSegments(long freed)
    {
        if (_sizes is null)
        {
            return;
        }

        StorageSegment[] segments =
        [
            new(SegmentKind.Freed, freed),
            new(SegmentKind.CanGo, Math.Max(_selected.NuGet + _selected.Npm - freed, 0)),
            new(SegmentKind.NuGet, Math.Max(_sizes.NuGet - _selected.NuGet, 0)),
            new(SegmentKind.Npm, Math.Max(_sizes.Npm - _selected.Npm, 0)),
            new(SegmentKind.Other, _sizes.Others.Sum(o => o.Bytes)),
        ];
        Segments = [.. segments.Where(s => s.Bytes > 0)];
    }

    private async Task<Notice> DeleteAsync(CleanupPlan plan)
    {
        using var cleanupLock = CleanupLock.TryTake(services.LockFile);
        if (cleanupLock is null)
        {
            return new(NoticeKind.Warning, "Another cleanup is running", "Nothing was deleted. Try again when it's done.");
        }

        using CancellationTokenSource stop = new();
        _cleanup = stop;
        IsStopping = false;
        FreedBytes = 0;
        Notice = null;
        State = CleanupState.Cleaning;
        try
        {
            var freed = 0L;
            var work = Task.Run(() => plan.Execute(bytes => Interlocked.Add(ref freed, bytes), stop.Token));
            while (await Task.WhenAny(work, Task.Delay(ProgressInterval)) != work)
            {
                FreedBytes = Interlocked.Read(ref freed);
                UpdateSegments(FreedBytes);
            }

            var result = await work;
            FreedBytes = result.FreedBytes;
            UpdateSegments(FreedBytes);
            return Describe(result, stop.IsCancellationRequested);
        }
        catch (Exception e) when (Errors.IsExpected(e))
        {
            return new(NoticeKind.Error, "The cleanup stopped early", Errors.GetMessage(e));
        }
        finally
        {
            _cleanup = null;
            IsStopping = false;
        }
    }

    private static Notice Describe(CleanupResult result, bool wasStopped)
    {
        var freed = $"Freed {ByteSize.Format(result.FreedBytes)}";
        return (wasStopped, result.SkippedItems) switch
        {
            (true, _) => new(NoticeKind.Success, $"Stopped. {freed}", "Everything else is still in the cache."),
            (_, 0) => new(NoticeKind.Success, freed, "Your next build downloads a package again if it needs one."),
            (_, var skipped) => new(NoticeKind.Success, freed, $"{CleanupGroup.Count(skipped, "item")} stayed, because they're in use or the drive was too slow. The next cleanup tries again."),
        };
    }

    private sealed record ScanResult(CleanupPlan Plan, ProjectList Projects, IReadOnlyList<string> Notes);

    private sealed record CacheSizes(long NuGet, long Npm, IReadOnlyList<OtherCacheItem> Others);
}
