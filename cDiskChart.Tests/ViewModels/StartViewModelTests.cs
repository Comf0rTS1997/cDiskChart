using System.Globalization;
using System.Windows.Input;
using cDiskChart.History;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class StartViewModelTests
{
    private const string FolderPath = @"X:\Data";
    private const string OtherFolderPath = @"X:\Other";
    private const string ThirdFolderPath = @"X:\Third";
    private const long SavedBytes = 412_000;
    private const long TreeBytes = 14_000;
    private const long DriveTotal = 1000;
    private const long DriveFree = 200;

    [Fact]
    public void ElevationNotice_WithoutElevation_ShowsUntilDismissed()
    {
        var start = Create(new ViewModelTestElevation { IsElevated = false });
        var shown = start.IsElevationNoticeVisible;

        start.DismissElevationNoticeCommand.Execute(null);

        Assert.True(shown);
        Assert.False(start.IsElevationNoticeVisible);
    }

    [Fact]
    public void ElevationNotice_WhenElevated_IsHidden()
    {
        var start = Create(new ViewModelTestElevation());

        Assert.False(start.IsElevationNoticeVisible);
    }

    [Fact]
    public void RestartAsAdmin_AsksForElevation_AndADeclinedPromptKeepsTheNotice()
    {
        var elevation = new ViewModelTestElevation { IsElevated = false };
        var start = Create(elevation);

        start.RestartAsAdminCommand.Execute(null);

        Assert.Equal(1, elevation.RestartCalls);
        Assert.True(start.IsElevationNoticeVisible);
    }

    [Fact]
    public async Task Home_InTheShell_ShowsTheNoticeWithoutElevation()
    {
        var elevation = new ViewModelTestElevation { IsElevated = false };
        var main = ViewModelTestMain.Create(
            new ViewModelTestScanner(),
            new ViewModelTestDialogs(),
            new ViewModelTestDrives(),
            new ResultsStore(),
            new ViewModelTestHistory(),
            new ViewModelTestClock(),
            new ViewModelTestTheme(),
            elevation);
        await main.Start.RefreshTask;

        main.Start.RestartAsAdminCommand.Execute(null);

        Assert.True(main.Start.IsElevationNoticeVisible);
        Assert.Equal(1, elevation.RestartCalls);
    }

    [Fact]
    public async Task PageTitle_NamesHome_AndOtherScreensShowNone()
    {
        var main = ViewModelTestMain.Create(
            new ViewModelTestScanner(),
            new ViewModelTestDialogs(),
            new ViewModelTestDrives(),
            new ResultsStore(),
            new ViewModelTestHistory(),
            new ViewModelTestClock(),
            new ViewModelTestTheme(),
            new ViewModelTestElevation());
        await main.Start.RefreshTask;
        var homeTitle = main.CurrentScreen.PageTitle;

        main.OpenPathCommand.Execute(@"X:\Data");
        main.ShowScanDetailsCommand.Execute(null);
        var detail = main.CurrentScreen;
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;

        Assert.Equal("Drives", homeTitle);
        Assert.IsType<ScanningViewModel>(detail);
        Assert.Equal(string.Empty, detail.PageTitle);
    }

    [Fact]
    public void ScanDroppedFolder_ForwardsThePathToOpenPath()
    {
        var opened = new List<string>();
        var start = Create(new ViewModelTestElevation(), new MvvmRelayCommand<string>(opened.Add));

        var enabled = start.ScanDroppedFolderCommand.CanExecute(FolderPath);
        start.ScanDroppedFolderCommand.Execute(FolderPath);

        Assert.True(enabled);
        Assert.Equal(new[] { FolderPath }, opened);
    }

    [Fact]
    public void ScanDroppedFolder_WhileAScanIsAttached_IsDisabledAndDoesNothing()
    {
        var opened = new List<string>();
        var start = Create(new ViewModelTestElevation(), new MvvmRelayCommand<string>(opened.Add));
        using var pause = new ScanPauseGate();
        start.AttachScan(new ScanningViewModel(FolderPath, new ScanningEstimator(ScanningEstimateBasis.ForFolder()), new ViewModelTestClock(), pause, ViewModelTestTree.NoScanCommand()));

        var enabled = start.ScanDroppedFolderCommand.CanExecute(OtherFolderPath);
        start.ScanDroppedFolderCommand.Execute(OtherFolderPath);

        Assert.False(enabled);
        Assert.Empty(opened);
    }

    [Fact]
    public async Task Rows_AreDrivesOnly_AndAKeptResultWinsOverItsSnapshot()
    {
        var clock = new ViewModelTestClock();
        var now = clock.GetUtcNow();
        var store = new ResultsStore();
        var history = new ViewModelTestHistory();
        var drives = ViewModelTestFixedDrives.Lettered(3, DriveTotal, DriveFree);
        var roots = drives.GetDrives().Select(drive => drive.Root).ToList();
        history.Seed(roots[0], now.AddDays(-3), SavedBytes);
        history.Seed(roots[1], now.AddDays(-1), SavedBytes);
        history.Seed(FolderPath, now.AddDays(-1), SavedBytes);
        Keep(store, roots[0], now.AddHours(-2));
        Keep(store, roots[2], now.AddDays(-2));
        Keep(store, ThirdFolderPath, now.AddHours(-1));
        var start = Create(new ViewModelTestElevation(), ViewModelTestTree.NoScanCommand(), drives, store, history, clock);

        start.RefreshCommand.Execute(null);
        await start.RefreshTask;

        Assert.Equal(roots, start.Rows.Select(row => row.Root));
        Assert.All(start.Rows, row => Assert.IsType<StartDriveViewModel>(row));
        Assert.All(start.Rows, row => Assert.True(row.IsScanned));
        Assert.Equal("Scanned 2 h ago · " + SizeFormatter.Format(TreeBytes), start.Rows[0].ScannedText);
        Assert.Equal("Scanned 1 d ago · " + SizeFormatter.Format(SavedBytes), start.Rows[1].ScannedText);
        Assert.Equal(new[] { FolderPath }, history.Forgotten);
        Assert.Null(start.FindSaved(FolderPath));
    }

    [Fact]
    public async Task Opening_ASavedScan_ShowsItInTheStatus_AndDisablesThePickerUntilItEnds()
    {
        var start = Create(new ViewModelTestElevation());
        start.RefreshCommand.Execute(null);
        await start.RefreshTask;
        var driveStatus = start.StatusText;

        start.AttachOpening(FolderPath);
        var opening = start.StatusText;
        var pickerWhileOpening = start.ScanFolderCommand.CanExecute(null);
        start.DetachOpening();

        Assert.Equal(string.Format(CultureInfo.CurrentCulture, StartViewModel.OpeningSavedStatusFormat, FolderPath), opening);
        Assert.False(pickerWhileOpening);
        Assert.Equal(driveStatus, start.StatusText);
        Assert.True(start.ScanFolderCommand.CanExecute(null));
    }

    private static void Keep(ResultsStore store, string path, DateTimeOffset scannedAt)
    {
        var (results, _) = ViewModelTestTree.CreateResults(ViewModelTestMain.CreateTree(path), ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        store.Keep(new ResultsStoreEntry(results, null, scannedAt));
    }

    private static StartViewModel Create(IElevationService elevation)
    {
        return Create(elevation, ViewModelTestTree.NoScanCommand());
    }

    private static StartViewModel Create(IElevationService elevation, ICommand openPathCommand)
    {
        return Create(elevation, openPathCommand, new ViewModelTestDrives(), new ResultsStore(), new ViewModelTestHistory(), new ViewModelTestClock());
    }

    private static StartViewModel Create(IElevationService elevation, ICommand openPathCommand, IDriveService drives, IResultsStore store, IScanHistoryStore history, TimeProvider clock)
    {
        var noCommand = ViewModelTestTree.NoScanCommand();
        return new StartViewModel(
            drives,
            new ViewModelTestDialogs(),
            elevation,
            store,
            history,
            clock,
            openPathCommand,
            noCommand,
            noCommand);
    }
}
