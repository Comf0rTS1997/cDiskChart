using System.Globalization;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Progress&lt;T&gt; marshals reports to the UI thread, so the counters bind directly.</summary>
public sealed class ScanningViewModel : ScreenViewModel
{
    private const int MaxPathLength = 96;
    private const string Ellipsis = "…";
    private const string FileCountFormat = "N0";
    private const string ScanningStatusFormat = "Scanning {0}…";
    private const string PausedStatusFormat = "Paused scanning {0}";
    private const string CancelingStatus = "Canceling scan…";
    internal const string PausedPhase = "Paused";
    internal const string StoppingPhase = "Stopping…";
    internal const string ComparingPhase = "Comparing with the last scan…";

    // Every text change makes WPF re-open the font file on the UI thread, so the screen refreshes at 4 Hz.
    private static readonly TimeSpan refreshInterval = TimeSpan.FromMilliseconds(250);

    private readonly ScanningEstimator estimator;
    private readonly TimeProvider clock;
    private readonly ScanPauseGate pauseGate;
    private readonly long startTimestamp;
    private string filesText = 0.ToString(FileCountFormat, CultureInfo.CurrentCulture);
    private string bytesText = SizeFormatter.Format(0);
    private string currentPath = string.Empty;
    private string elapsedText = ScanningFormat.FormatElapsed(TimeSpan.Zero);
    private string etaText = ScanningFormat.EstimatingText;
    private string latestEta = ScanningFormat.EstimatingText;
    private string rateText = ScanningFormat.FormatRate(0, 0);
    private string percentText = string.Empty;
    private string phaseText = string.Empty;
    private string summaryText = ScanningFormat.EstimatingText;
    private FileNode? previewRoot;
    private IReadOnlyList<ScanningPreviewItem> previewItems = Array.Empty<ScanningPreviewItem>();
    private double fraction;
    private bool hasEstimate;
    private bool isCanceling;
    private bool isComparing;
    private bool isPaused;
    private bool canPause = true;
    private bool isStopped;
    private long pausedTimestamp;
    private TimeSpan pausedTotal;
    private TimeSpan stoppedElapsed;
    private TimeSpan nextRefresh;

    public ScanningViewModel(string rootPath, ScanningEstimator estimator, TimeProvider clock, ScanPauseGate pauseGate, ICommand cancelCommand)
    {
        RootPath = rootPath;
        this.estimator = estimator;
        this.clock = clock;
        this.pauseGate = pauseGate;
        startTimestamp = clock.GetTimestamp();
        CancelCommand = cancelCommand;
        PauseCommand = new MvvmRelayCommand(TogglePause, () => CanPause);
        BasisText = ScanningFormat.DescribeBasis(estimator.Basis);
        Progress = new Progress<ScanProgress>(Report);
        StatusText = FormatStatus(ScanningStatusFormat);
    }

    public string RootPath { get; }

    public ICommand CancelCommand { get; }

    /// <summary>Pauses or resumes the file walk.</summary>
    public ICommand PauseCommand { get; }

    public IProgress<ScanProgress> Progress { get; }

    public ScanningEstimateBasis Basis => estimator.Basis;

    /// <summary>Folder estimates are guesses, so the view labels them as such.</summary>
    public bool IsApproximate => estimator.Basis.IsApproximate;

    public string BasisText { get; }

    public string FilesText
    {
        get => filesText;
        private set => SetProperty(ref filesText, value, nameof(FilesText));
    }

    public string BytesText
    {
        get => bytesText;
        private set => SetProperty(ref bytesText, value, nameof(BytesText));
    }

    public string CurrentPath
    {
        get => currentPath;
        private set => SetProperty(ref currentPath, value, nameof(CurrentPath));
    }

    public string ElapsedText
    {
        get => elapsedText;
        private set => SetProperty(ref elapsedText, value, nameof(ElapsedText));
    }

    /// <summary>Empty while paused, since no time left is honest then.</summary>
    public string EtaText
    {
        get => etaText;
        private set => SetProperty(ref etaText, value, nameof(EtaText));
    }

    public string RateText
    {
        get => rateText;
        private set => SetProperty(ref rateText, value, nameof(RateText));
    }

    public string PercentText
    {
        get => percentText;
        private set => SetProperty(ref percentText, value, nameof(PercentText));
    }

    public double Fraction
    {
        get => fraction;
        private set => SetProperty(ref fraction, value, nameof(Fraction));
    }

    /// <summary>The bar stays indeterminate until the estimator trusts its numbers.</summary>
    public bool HasEstimate
    {
        get => hasEstimate;
        private set => SetProperty(ref hasEstimate, value, nameof(HasEstimate));
    }

    public bool IsCanceling
    {
        get => isCanceling;
        private set => SetProperty(ref isCanceling, value, nameof(IsCanceling));
    }

    /// <summary>Names a pause or the step after the file walk, so a long save or stop never looks like a hang.</summary>
    public string PhaseText
    {
        get => phaseText;
        private set => SetProperty(ref phaseText, value, nameof(PhaseText));
    }

    public bool IsPaused
    {
        get => isPaused;
        private set => SetProperty(ref isPaused, value, nameof(IsPaused));
    }

    /// <summary>Only the file walk can pause, so this turns false once it ends or a cancel starts.</summary>
    public bool CanPause
    {
        get => canPause;
        private set
        {
            if (SetProperty(ref canPause, value, nameof(CanPause)))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Folder-level tree of what is scanned so far, replaced about once a second; null before the first snapshot.</summary>
    public FileNode? PreviewRoot
    {
        get => previewRoot;
        private set => SetProperty(ref previewRoot, value, nameof(PreviewRoot));
    }

    /// <summary>The biggest top-level folders so far, largest first.</summary>
    public IReadOnlyList<ScanningPreviewItem> PreviewItems
    {
        get => previewItems;
        private set => SetProperty(ref previewItems, value, nameof(PreviewItems));
    }

    /// <summary>The home row's one-line status, refreshed with the other texts.</summary>
    public string SummaryText
    {
        get => summaryText;
        private set => SetProperty(ref summaryText, value, nameof(SummaryText));
    }

    public void MarkCanceling()
    {
        IsCanceling = true;
        CanPause = false;
        StatusText = CancelingStatus;
        PhaseText = StoppingPhase;
        RefreshSummary();
    }

    /// <summary>A cancel already under way keeps its own phase, since comparing would no longer finish.</summary>
    public void MarkComparing()
    {
        if (isCanceling)
        {
            return;
        }

        isComparing = true;
        CanPause = false;
        PhaseText = ComparingPhase;
        RefreshSummary();
    }

    /// <summary>Stops late progress reports from changing the counters and returns the time the walk spent unpaused.</summary>
    public TimeSpan Stop()
    {
        if (!isStopped)
        {
            stoppedElapsed = GetActiveElapsed();
            isStopped = true;
            CanPause = false;
        }

        return stoppedElapsed;
    }

    /// <summary>Public so tests can drive the screen without the Progress&lt;T&gt; dispatcher hop.</summary>
    public void Report(ScanProgress progress)
    {
        // Reports already queued on the dispatcher may still arrive after the scan ended.
        if (isStopped)
        {
            return;
        }

        if (progress.Preview is { } preview)
        {
            ShowPreview(preview);
        }

        var elapsed = GetActiveElapsed();
        var estimate = estimator.Update(progress, elapsed);
        if (elapsed < nextRefresh)
        {
            return;
        }

        nextRefresh = elapsed + refreshInterval;
        FilesText = progress.Files.ToString(FileCountFormat, CultureInfo.CurrentCulture);
        BytesText = SizeFormatter.Format(progress.Bytes);
        CurrentPath = TrimMiddle(progress.CurrentPath);
        ElapsedText = ScanningFormat.FormatElapsed(elapsed);
        latestEta = ScanningFormat.FormatEta(estimate);
        EtaText = isPaused ? string.Empty : latestEta;
        RateText = ScanningFormat.FormatRate(estimate.FilesPerSecond, estimate.BytesPerSecond);
        HasEstimate = estimate.HasEstimate;
        Fraction = estimate.Fraction;
        PercentText = estimate.HasEstimate ? ScanningFormat.FormatPercent(estimate.Fraction) : string.Empty;
        RefreshSummary();
    }

    // Snapshots arrive about once a second, so they skip the 4 Hz text throttle.
    private void ShowPreview(FileNode preview)
    {
        PreviewItems = ScanningPreviewItem.ListLargest(preview);
        var basis = estimator.Basis;
        if (basis.HasDriveSpace)
        {
            // Hidden space here is the used space not scanned yet, so it shrinks as the folders grow.
            DriveSpaceInfo.AddDriveSynthetics(preview, basis.DriveTotalBytes, basis.DriveFreeBytes);
        }

        PreviewRoot = preview;
    }

    private void TogglePause()
    {
        if (!canPause)
        {
            return;
        }

        if (isPaused)
        {
            Resume();
            return;
        }

        Pause();
    }

    private void Pause()
    {
        pauseGate.Pause();
        pausedTimestamp = clock.GetTimestamp();
        IsPaused = true;
        EtaText = string.Empty;
        StatusText = FormatStatus(PausedStatusFormat);
        PhaseText = PausedPhase;
        RefreshSummary();
    }

    private void Resume()
    {
        pausedTotal += clock.GetElapsedTime(pausedTimestamp);
        IsPaused = false;
        pauseGate.Resume();
        EtaText = latestEta;
        StatusText = FormatStatus(ScanningStatusFormat);
        PhaseText = string.Empty;
        RefreshSummary();
    }

    // Paused time is left out, so elapsed time, rates and the time left all describe the walk itself.
    private TimeSpan GetActiveElapsed()
    {
        var paused = isPaused ? pausedTotal + clock.GetElapsedTime(pausedTimestamp) : pausedTotal;
        return clock.GetElapsedTime(startTimestamp) - paused;
    }

    private void RefreshSummary()
    {
        SummaryText = ComposeSummary();
    }

    private string ComposeSummary()
    {
        if (isCanceling)
        {
            return StoppingPhase;
        }

        if (isComparing)
        {
            return ComparingPhase;
        }

        if (isPaused)
        {
            return hasEstimate ? ScanningFormat.FormatSummary(PausedPhase, percentText) : PausedPhase;
        }

        return hasEstimate ? ScanningFormat.FormatSummary(percentText, latestEta) : ScanningFormat.EstimatingText;
    }

    private string FormatStatus(string format)
    {
        return string.Format(CultureInfo.CurrentCulture, format, RootPath);
    }

    private static string TrimMiddle(string path)
    {
        if (path.Length <= MaxPathLength)
        {
            return path;
        }

        var keep = (MaxPathLength - Ellipsis.Length) / 2;
        return string.Concat(path.AsSpan(0, keep), Ellipsis, path.AsSpan(path.Length - keep));
    }
}
