using System.IO;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;

namespace cDiskChart.ViewModels;

/// <summary>Split out so a scan's run from home to its results reads apart from the shell.</summary>
public sealed partial class MainViewModel
{
    private const string ScanFailedTitle = "Scan failed";

    private readonly MvvmRelayCommand hideScanDetailsCommand;
    private CancellationTokenSource? scanCancellation;
    private ScanningViewModel? activeScan;

    /// <summary>The running scan, shown on its home row and on the detail screen; null when none runs.</summary>
    public ScanningViewModel? ActiveScan
    {
        get => activeScan;
        private set => SetProperty(ref activeScan, value, nameof(ActiveScan));
    }

    /// <summary>Opens the detail screen of the running scan.</summary>
    public ICommand ShowScanDetailsCommand { get; }

    /// <summary>Leaves the detail screen for home while the scan keeps running.</summary>
    public ICommand HideScanDetailsCommand => hideScanDetailsCommand;

    /// <summary>True while the running scan's detail screen is shown, so the shell offers its way back.</summary>
    public bool IsScanDetailsShown => currentScreen is ScanningViewModel;

    private async Task ScanAsync(string path)
    {
        using var cancellation = new CancellationTokenSource();
        var pause = new ScanPauseGate();
        var scanning = new ScanningViewModel(path, new ScanningEstimator(CreateEstimateBasis(path)), clock, pause, CancelScanCommand);
        var isDrive = ResultsStore.IsDriveRoot(path);
        BeginScan(cancellation, scanning);
        Task<FileNode>? walk = null;
        string? historyFailure = null;
        try
        {
            walk = scanner.ScanAsync(path, scanning.Progress, pause, cancellation.Token);

            // WaitAsync lets Esc leave at once, because background-priority workers can take seconds to wind down.
            var root = await walk.WaitAsync(cancellation.Token);
            var duration = scanning.Stop();
            var scannedAt = clock.GetUtcNow();
            await AddDriveSpaceIfDriveRootAsync(root, cancellation.Token);

            // The new tree is not shared with any view yet, so its totals are safe to compute on the pool while it is compared.
            var summary = Task.Run(() => ResultsTreeSummary.Compute(root));
            var comparison = isDrive ? await CompareWithHistoryAsync(scanning, root, scannedAt, cancellation.Token) : HistoryComparison.None;
            var entry = await CreateEntryAsync(root, summary, duration, comparison.Diff, scannedAt, cancellation.Token);

            // Only drives are kept, so a folder result lives only while it is shown.
            if (isDrive)
            {
                store.Keep(entry);
            }

            ShowResults(entry);
            historyFailure = comparison.FailureMessage;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            LeaveScan(scanning);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LeaveScan(scanning);
            dialogs.ShowError(ScanFailedTitle, exception.Message);
        }
        finally
        {
            // Any other failure also leaves the scan, then propagates to the app-level error handler.
            LeaveScan(scanning);
            EndScan(walk, pause);
        }

        ReportHistoryFailure(historyFailure);
    }

    /// <summary>Home stays shown while the scan runs, so its row shows the progress and the other locations stay in view.</summary>
    private void BeginScan(CancellationTokenSource cancellation, ScanningViewModel scanning)
    {
        scanCancellation = cancellation;
        OnPropertyChanged(nameof(IsScanning));
        ActiveScan = scanning;
        if (currentScreen != Start)
        {
            ShowStart();
        }

        Start.AttachScan(scanning);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Safe to call more than once, so every way out of a scan can use it.</summary>
    private void LeaveScan(ScanningViewModel scanning)
    {
        scanning.Stop();
        Start.DetachScan();
        if (currentScreen == scanning)
        {
            ShowStart();
        }
    }

    private void EndScan(Task<FileNode>? walk, ScanPauseGate pause)
    {
        ActiveScan = null;
        scanCancellation = null;
        OnPropertyChanged(nameof(IsScanning));
        DisposeWhenWalkEnds(walk, pause);
        CommandManager.InvalidateRequerySuggested();
    }

    // Abandoned workers may still wait on the gate, so it lives until the walk itself has ended.
    private static void DisposeWhenWalkEnds(Task<FileNode>? walk, ScanPauseGate pause)
    {
        if (walk is null)
        {
            pause.Dispose();
            return;
        }

        walk.ContinueWith(_ => pause.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private ScanningEstimateBasis CreateEstimateBasis(string path)
    {
        if (store.Find(path) is { } kept)
        {
            return ScanningEstimateBasis.ForRescan(kept.Results.ScannedBytes, kept.Results.Root.FileCount);
        }

        return Start.FindDrive(path) is { } drive ? ScanningEstimateBasis.ForDrive(drive.Total, drive.Free) : ScanningEstimateBasis.ForFolder();
    }

    private void ShowScanDetails()
    {
        if (activeScan is null || IsDialogOpen)
        {
            return;
        }

        CurrentScreen = activeScan;
    }

    private void HideScanDetails()
    {
        if (currentScreen is not ScanningViewModel)
        {
            return;
        }

        ShowStart();
    }

    private void CancelScan()
    {
        if (scanCancellation is null)
        {
            return;
        }

        activeScan?.MarkCanceling();
        scanCancellation.Cancel();
    }

    private async Task AddDriveSpaceIfDriveRootAsync(FileNode root, CancellationToken cancellationToken)
    {
        // WaitAsync lets Esc abandon a drive query that is stuck on slow media.
        var drives = await Task.Run(driveService.GetDrives, cancellationToken).WaitAsync(cancellationToken);
        var drive = drives.FirstOrDefault(entry => IsSameDirectory(entry.Root, root.FullPath));
        if (drive is null)
        {
            return;
        }

        DriveSpaceInfo.AddDriveSynthetics(root, drive.Total, drive.Free);
    }

    private static bool IsSameDirectory(string left, string right)
    {
        return string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.OrdinalIgnoreCase);
    }
}
