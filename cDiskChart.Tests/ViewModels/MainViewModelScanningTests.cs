using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelScanningTests
{
    private const string FolderPath = @"X:\Data";
    private const string OtherFolderPath = @"X:\Other";
    private const string DriveRoot = @"Y:\";
    private const long DriveTotal = 1000;
    private const long DriveFree = 200;
    private const string IoFailureMessage = "The device is not ready.";

    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ResultsStore store = new();
    private readonly ViewModelTestHistory history = new();
    private readonly ViewModelTestClock clock = new();

    [Fact]
    public async Task Scan_FromAHomeRow_KeepsHomeShownAndAttachesTheScanToThatRow()
    {
        var main = await CreateMainAsync();
        var rows = main.Start.Rows;
        var drive = rows.Single();

        main.Start.OpenCommand.Execute(drive);

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.True(main.IsScanning);
        Assert.NotNull(main.ActiveScan);
        Assert.Same(main.ActiveScan, drive.Scan);
        Assert.True(drive.IsScanning);
        Assert.Same(rows, main.Start.Rows);
        await CancelAsync(main);
    }

    [Fact]
    public async Task Scan_OfAFolderWithoutARow_AddsATemporaryRowThatGoesWhenCanceled()
    {
        var main = await CreateMainAsync();

        main.OpenPathCommand.Execute(FolderPath);
        var temporary = Assert.IsType<StartFolderViewModel>(main.Start.Rows[^1]);
        var rowCount = main.Start.Rows.Count;
        var scanningWhileRunning = temporary.IsScanning;
        await CancelAsync(main);

        Assert.Equal(2, rowCount);
        Assert.Equal(FolderPath, temporary.Root);
        Assert.True(scanningWhileRunning);
        Assert.False(temporary.IsScanned);
        Assert.False(temporary.IsScanning);
        Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
    }

    [Fact]
    public async Task Cancel_OnHome_KeepsTheStoppedScanOnTheRowUntilTheNextRebuild()
    {
        var main = await CreateMainAsync();
        var drive = main.Start.Rows.Single();
        main.Start.OpenCommand.Execute(drive);
        var scan = Assert.IsType<ScanningViewModel>(main.ActiveScan);

        await CancelAsync(main);
        var rowAfterCancel = main.Start.Rows.Single();
        var scanAfterCancel = drive.Scan;
        var scanningAfterCancel = drive.IsScanning;
        main.Start.RebuildRows();

        Assert.Same(drive, rowAfterCancel);
        Assert.Same(scan, scanAfterCancel);
        Assert.False(scanningAfterCancel);
        Assert.False(scan.CanPause);
        Assert.False(scan.PauseCommand.CanExecute(null));
        Assert.Null(main.Start.Rows.Single().Scan);
    }

    [Fact]
    public async Task HomeStatus_MirrorsTheRunningScan_AndReturnsToTheDriveStatusWhenItEnds()
    {
        var main = await CreateMainAsync();
        var driveStatus = main.Start.StatusText;
        main.Start.OpenCommand.Execute(main.Start.Rows.Single());
        var scan = Assert.IsType<ScanningViewModel>(main.ActiveScan);

        var running = main.Start.StatusText;
        var scanRunning = scan.StatusText;
        scan.PauseCommand.Execute(null);
        var paused = main.Start.StatusText;
        main.Start.RefreshCommand.Execute(null);
        await main.Start.RefreshTask.WaitAsync(hangLimit);
        var afterRefresh = main.Start.StatusText;
        var scanPaused = scan.StatusText;
        await CancelAsync(main);

        Assert.Equal(scanRunning, running);
        Assert.Contains(DriveRoot, running);
        Assert.StartsWith(ScanningViewModel.PausedPhase, paused);
        Assert.Equal(scanPaused, afterRefresh);
        Assert.Equal(driveStatus, main.Start.StatusText);
        Assert.NotEqual(driveStatus, running);
    }

    [Fact]
    public async Task Scan_OfAFolder_ThatFinishes_IsShownWithoutBeingSavedKeptOrListed()
    {
        var main = await CreateMainAsync();

        main.OpenPathCommand.Execute(FolderPath);
        scanner.Complete(ViewModelTestMain.CreateTree(FolderPath));
        await main.ScanTask.WaitAsync(hangLimit);
        var shown = main.CurrentScreen;
        var rowsWhileShown = main.Start.Rows;
        main.GoHomeCommand.Execute(null);
        await main.Start.RefreshTask.WaitAsync(hangLimit);

        Assert.IsType<ResultsViewModel>(shown);
        Assert.IsType<StartDriveViewModel>(Assert.Single(rowsWhileShown));
        Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.Equal(0, history.CompareCalls);
        Assert.Empty(store.Entries);
        Assert.Null(main.ActiveScan);
    }

    [Fact]
    public async Task ScanFolder_PicksAFolderAndScansItOnAHomeRow()
    {
        var main = await CreateMainAsync();
        dialogs.PickedFolder = FolderPath;

        main.Start.ScanFolderCommand.Execute(null);

        var row = main.Start.Rows[^1];
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Equal(FolderPath, row.Root);
        Assert.Same(main.ActiveScan, row.Scan);
        await CancelAsync(main);
    }

    [Fact]
    public async Task Rescan_FromResults_ShowsHomeWithTheScanOnTheLocationsRow()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);

        main.RescanCommand.Execute(null);

        var drive = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.False(main.IsResultsVisible);
        Assert.Same(main.ActiveScan, drive.Scan);
        Assert.True(drive.IsScanned);
        await CancelAsync(main);
    }

    [Fact]
    public async Task ScanThisFolder_FromResults_ShowsHomeWithTheScanOnATemporaryRow()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, DriveRoot);
        var docs = results.Root.Children.Single(child => child.Name == "Docs");

        results.Actions.ScanFolderCommand.Execute(docs);

        var row = Assert.IsType<StartFolderViewModel>(main.Start.Rows[^1]);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Equal(2, main.Start.Rows.Count);
        Assert.Equal(docs.FullPath, row.Root);
        Assert.Same(main.ActiveScan, row.Scan);
        await CancelAsync(main);
    }

    [Fact]
    public async Task DriveRefresh_DuringAScan_KeepsTheScanOnTheRebuiltRow()
    {
        var main = await CreateMainAsync();
        main.Start.OpenCommand.Execute(main.Start.Rows.Single());
        var before = main.Start.Rows.Single();

        main.Start.RefreshCommand.Execute(null);
        await main.Start.RefreshTask.WaitAsync(hangLimit);

        var after = main.Start.Rows.Single();
        Assert.NotSame(before, after);
        Assert.Same(main.ActiveScan, after.Scan);
        await CancelAsync(main);
    }

    [Fact]
    public async Task Details_ShowsTheRunningScan_AndBackReturnsHomeWhileItKeepsRunning()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var scan = Assert.IsType<ScanningViewModel>(main.ActiveScan);

        main.Start.ShowScanDetailsCommand.Execute(null);
        var detail = main.CurrentScreen;
        var shownOnDetail = main.IsScanDetailsShown;
        var backEnabled = main.HideScanDetailsCommand.CanExecute(null);
        main.HideScanDetailsCommand.Execute(null);

        Assert.Same(scan, detail);
        Assert.True(shownOnDetail);
        Assert.True(backEnabled);
        Assert.False(main.IsScanDetailsShown);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.True(main.IsScanning);
        Assert.Same(scan, main.ActiveScan);
        Assert.Same(scan, main.Start.Rows[^1].Scan);
        await CancelAsync(main);
    }

    [Fact]
    public async Task Escape_OnTheDetailScreen_ReturnsHomeWhileTheScanKeepsRunning()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var scan = Assert.IsType<ScanningViewModel>(main.ActiveScan);

        main.Start.ShowScanDetailsCommand.Execute(null);
        main.EscapeCommand.Execute(null);

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.True(main.IsScanning);
        Assert.False(scan.IsCanceling);
        Assert.Same(scan, main.ActiveScan);
        await CancelAsync(main);
    }

    [Fact]
    public async Task NavigateBack_OnTheDetailScreen_ReturnsHomeAndIsOffElsewhereOnHome()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var enabledOnHome = main.NavigateBackCommand.CanExecute(null);

        main.Start.ShowScanDetailsCommand.Execute(null);
        var enabledOnDetail = main.NavigateBackCommand.CanExecute(null);
        main.NavigateBackCommand.Execute(null);

        Assert.False(enabledOnHome);
        Assert.True(enabledOnDetail);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.True(main.IsScanning);
        await CancelAsync(main);
    }

    [Fact]
    public async Task Cancel_FromTheDetailScreen_ReturnsHomeAndDetachesTheScan()
    {
        var main = await CreateMainAsync();
        main.Start.OpenCommand.Execute(main.Start.Rows.Single());
        var scan = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        main.Start.ShowScanDetailsCommand.Execute(null);

        scan.CancelCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Null(main.ActiveScan);
        Assert.All(main.Start.Rows, row => Assert.False(row.IsScanning));
        Assert.False(main.Start.ShowScanDetailsCommand.CanExecute(null));
        Assert.False(scan.CanPause);
    }

    [Fact]
    public async Task Finish_FromTheDetailScreen_ShowsTheResults()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(DriveRoot);
        main.Start.ShowScanDetailsCommand.Execute(null);

        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await main.ScanTask.WaitAsync(hangLimit);

        var results = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.Same(results, store.Find(DriveRoot)!.Results);
        Assert.Null(main.ActiveScan);
        Assert.All(main.Start.Rows, row => Assert.False(row.IsScanning));
    }

    [Fact]
    public async Task Failure_FromTheDetailScreen_ReturnsHomeAndShowsTheError()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        main.Start.ShowScanDetailsCommand.Execute(null);

        scanner.Fail(new IOException(IoFailureMessage));
        await main.ScanTask.WaitAsync(hangLimit);

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Equal(new[] { IoFailureMessage }, dialogs.Errors);
        Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.False(main.IsScanning);
    }

    [Fact]
    public async Task WhileScanning_OpenRescanAndScanFolderAreDisabled_AndEnabledAgainAfterwards()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        main.GoHomeCommand.Execute(null);
        var drive = main.Start.Rows.OfType<StartDriveViewModel>().Single();
        main.OpenPathCommand.Execute(FolderPath);
        dialogs.PickedFolder = OtherFolderPath;

        var enabledWhileScanning = new[]
        {
            main.Start.OpenCommand.CanExecute(drive),
            main.Start.RescanCommand.CanExecute(drive),
            main.Start.ScanFolderCommand.CanExecute(null),
        };
        main.Start.ScanFolderCommand.Execute(null);
        main.Start.RescanCommand.Execute(drive);
        await CancelAsync(main);

        Assert.Equal(new[] { false, false, false }, enabledWhileScanning);
        Assert.Equal(2, scanner.Calls);
        Assert.True(main.Start.OpenCommand.CanExecute(drive));
        Assert.True(main.Start.RescanCommand.CanExecute(drive));
        Assert.True(main.Start.ScanFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task PauseOnTheRow_PausesTheGateTheScannerWaitsOn()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var scan = main.Start.Rows[^1].Scan!;

        scan.PauseCommand.Execute(null);
        var gatePaused = scanner.LastPause!.IsPaused;
        var phase = scan.PhaseText;
        await CancelAsync(main);

        Assert.True(gatePaused);
        Assert.Equal(ScanningViewModel.PausedPhase, phase);
    }

    private async Task<MainViewModel> CreateMainAsync()
    {
        var drives = new ViewModelTestFixedDrives(new[] { new DriveEntry(DriveRoot, "Data", DriveTotal, DriveFree, "Fixed") });
        var main = ViewModelTestMain.Create(scanner, dialogs, drives, store, history, clock);
        await main.Start.RefreshTask;
        return main;
    }

    private async Task<ResultsViewModel> OpenAndScanAsync(MainViewModel main, string path)
    {
        main.OpenPathCommand.Execute(path);
        scanner.Complete(ViewModelTestMain.CreateTree(path));
        await main.ScanTask.WaitAsync(hangLimit);
        return Assert.IsType<ResultsViewModel>(main.CurrentScreen);
    }

    private static async Task CancelAsync(MainViewModel main)
    {
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);
    }
}
