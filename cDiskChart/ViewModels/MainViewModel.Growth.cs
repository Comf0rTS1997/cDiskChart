using System.Globalization;
using System.IO;
using System.Windows.Input;
using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.ViewModels;

/// <summary>Split out so saving each scan, building its growth view and switching to it read apart from the shell.</summary>
public sealed partial class MainViewModel
{
    private const string HistoryNotSavedTitle = "Scan history not saved";
    private const string HistoryNotClearedTitle = "Scan history not cleared";
    internal const string GrowthToolTipFormat = "Space added since the last scan on {0:g}";
    internal const string NoGrowthToolTip = "No earlier scan of this location to compare with";

    /// <summary>True while the shown result has an earlier scan of its location to compare with.</summary>
    public bool IsGrowthAvailable => Results is not null && shownEntry?.Growth is not null;

    public bool IsUsageShown => Results is { IsGrowth: false };

    public bool IsGrowthShown => Results is { IsGrowth: true };

    /// <summary>Says what the growth view shows, or why there is none.</summary>
    public string GrowthToolTip => IsGrowthAvailable && shownEntry?.Growth?.Growth is { } growth
        ? string.Format(CultureInfo.CurrentCulture, GrowthToolTipFormat, growth.PreviousScannedAt.ToLocalTime())
        : NoGrowthToolTip;

    public ICommand ShowUsageCommand { get; }

    public ICommand ShowGrowthCommand { get; }

    /// <summary>Every result opens in its usage view; the switch then offers its growth view.</summary>
    private void ShowResults(ResultsStoreEntry entry)
    {
        Show(entry, entry.Results);
    }

    private bool CanSwitchView()
    {
        return !IsDialogOpen && Results is { IsBusy: false };
    }

    private void ShowUsage()
    {
        ShowView(shownEntry?.Results);
    }

    private void ShowGrowth()
    {
        ShowView(shownEntry?.Growth);
    }

    private void ShowView(ResultsViewModel? target)
    {
        if (target is not null && CanSwitchView())
        {
            CurrentScreen = target;
        }

        // A clicked segment checks itself, so both are re-synced even when the switch was refused.
        NotifyViewSwitchChanged();
    }

    private void NotifyViewSwitchChanged()
    {
        OnPropertyChanged(nameof(IsGrowthAvailable));
        OnPropertyChanged(nameof(IsUsageShown));
        OnPropertyChanged(nameof(IsGrowthShown));
        OnPropertyChanged(nameof(GrowthToolTip));
    }

    private async Task<HistoryComparison> CompareWithHistoryAsync(ScanningViewModel scanning, FileNode root, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        scanning.MarkComparing();

        // A clear asked for earlier must finish first, or it could delete the snapshot this scan saves.
        await historyClear.WaitAsync(cancellationToken);
        var compare = Task.Factory.StartNew(
            () => CompareInBackgroundMode(root, scannedAt, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        try
        {
            // An abandoned comparison stops at its next cancellation check and keeps the old snapshot.
            return new HistoryComparison(await compare.WaitAsync(cancellationToken), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new HistoryComparison(null, exception.Message);
        }
    }

    // Runs on its own thread, because background mode must be left on the thread that entered it.
    private ScanHistoryDiff? CompareInBackgroundMode(FileNode root, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        using var background = ScanBackgroundMode.Enter();
        return history.CompareAndSave(root, scannedAt, cancellationToken);
    }

    private async Task<ResultsStoreEntry> CreateEntryAsync(
        FileNode root,
        Task<ResultsTreeSummary> summary,
        TimeSpan duration,
        ScanHistoryDiff? diff,
        DateTimeOffset scannedAt,
        CancellationToken cancellationToken)
    {
        var usageSummary = await summary.WaitAsync(cancellationToken);

        // Built last of the awaits, so a cancel can never leave an undisposed view model behind.
        var growth = diff is null ? null : await CreateGrowthAsync(diff, duration, cancellationToken);
        var results = new ResultsViewModel(root, usageSummary, duration, CreateDeleter(root), resultsServices);
        return new ResultsStoreEntry(results, growth, scannedAt);
    }

    // The growth tree is its own tree, so it gets its own deleter and read gate.
    private async Task<ResultsViewModel> CreateGrowthAsync(ScanHistoryDiff diff, TimeSpan duration, CancellationToken cancellationToken)
    {
        var summary = await Task.Run(() => ResultsTreeSummary.Compute(diff.Root)).WaitAsync(cancellationToken);
        var growth = new ResultsGrowthInfo(diff.PreviousScannedAt);
        return new ResultsViewModel(diff.Root, summary, duration, CreateDeleter(diff.Root), resultsServices, growth);
    }

    private NodeDeleter CreateDeleter(FileNode root)
    {
        return new NodeDeleter(root, resultsServices);
    }

    /// <summary>Shown once the scan has ended and its results are up, because a failed save only costs the next scan its growth view.</summary>
    private void ReportHistoryFailure(string? failureMessage)
    {
        if (failureMessage is null)
        {
            return;
        }

        dialogs.ShowError(HistoryNotSavedTitle, failureMessage);
    }

    private async Task ClearSavedScansAsync(Task earlierClear)
    {
        // Chained, so a scan that waits for the latest clear also waits for every earlier one.
        await earlierClear;
        try
        {
            // Off the UI thread, since it waits for any abandoned comparison that still holds the store.
            await Task.Run(history.Clear);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError(HistoryNotClearedTitle, exception.Message);
        }
    }

    /// <summary>A failed save still yields the scan, so the failure travels beside the missing diff.</summary>
    private sealed record HistoryComparison(ScanHistoryDiff? Diff, string? FailureMessage)
    {
        /// <summary>A folder scan is neither compared nor saved, so it has no growth and nothing to report.</summary>
        public static HistoryComparison None { get; } = new(null, null);
    }
}
