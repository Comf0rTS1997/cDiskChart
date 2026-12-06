using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelSavedScanTests
{
    private const string FolderPath = @"X:\Data";
    private const string OtherFolderPath = @"X:\Other";
    private const string DriveRoot = @"Y:\";
    private const string OtherDriveRoot = @"Z:\";
    private const long DriveTotal = 1000;
    private const long DriveFree = 200;
    private const long TreeBytes = 14_000;
    private const long TreeFiles = 3;
    private const long SavedBytes = 412_000;
    private const string UnreadableMessage = "The saved scan cannot be read.";
    private const string LockedMessage = "The process cannot access the file because it is being used by another process.";

    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ResultsStore store = new();
    private readonly ViewModelTestHistory history = new();
    private readonly ViewModelTestClock clock = new();

    [Fact]
    public async Task Home_WithASavedDriveScan_ShowsTheDriveRowAsScanned()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-2), SavedBytes);

        var main = await CreateMainAsync();

        var drive = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.True(drive.IsScanned);
        Assert.Equal("Scanned 2 d ago · " + SizeFormatter.Format(SavedBytes), drive.ScannedText);
    }

    [Fact]
    public async Task Home_WithASavedFolderScan_ShowsNoRowForIt_ForgetsIt_AndScansItWhenOpened()
    {
        history.Seed(FolderPath, clock.GetUtcNow().AddHours(-3), SavedBytes);
        history.Seed(DriveRoot, clock.GetUtcNow().AddHours(-3), SavedBytes);

        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);

        var drive = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.True(drive.IsScanned);
        Assert.Equal(new[] { FolderPath }, history.Forgotten);
        Assert.Null(main.Start.FindSaved(FolderPath));
        Assert.Equal(1, scanner.Calls);
        Assert.Equal(0, history.LoadCalls);
        Assert.Equal(ScanningEstimateBasis.ForFolder(), scanning.Basis);
    }

    [Fact]
    public async Task Home_WhenAFolderSnapshotCannotBeDeleted_ReportsItAndListsNoSavedScan()
    {
        history.Seed(FolderPath, clock.GetUtcNow().AddHours(-3), SavedBytes);
        history.Seed(DriveRoot, clock.GetUtcNow().AddHours(-3), SavedBytes);
        history.ForgetFailure = new IOException(LockedMessage);

        var main = await CreateMainAsync();

        var drive = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.False(drive.IsScanned);
        Assert.Equal(new[] { LockedMessage }, dialogs.Errors);
    }

    [Fact]
    public async Task Home_WithAnOldSnapshotWithoutItsSize_SaysOnlyWhenItWasScanned()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-2), null);

        var main = await CreateMainAsync();

        Assert.Equal("Scanned 2 d ago", FindRow(main, DriveRoot).ScannedText);
    }

    [Fact]
    public async Task Open_OfASavedScan_ShowsItWithoutScanning_AndKeepsItWithTheSavedTime()
    {
        var savedAt = clock.GetUtcNow().AddDays(-2);
        history.Seed(DriveRoot, savedAt, TreeBytes);
        var main = await CreateMainAsync();
        var driveStatus = main.Start.StatusText;

        var results = await OpenSavedAsync(main, DriveRoot);

        var entry = store.Find(DriveRoot)!;
        Assert.Equal(0, scanner.Calls);
        Assert.Equal(1, history.LoadCalls);
        Assert.Same(results, entry.Results);
        Assert.Equal(savedAt, entry.ScannedAt);
        Assert.Null(entry.Growth);
        Assert.False(main.IsGrowthAvailable);
        Assert.Equal(TreeBytes, results.ScannedBytes);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, ResultsText.SavedStatusFormat, DriveRoot, SizeFormatter.Format(TreeBytes), TreeFiles, savedAt.ToLocalTime()),
            results.StatusText);
        Assert.Equal(driveStatus, main.Start.StatusText);
    }

    [Fact]
    public async Task Open_OfASavedDriveScan_AddsTheDrivesCurrentFreeSpace()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        var main = await CreateMainAsync();

        main.Start.OpenCommand.Execute(main.Start.Rows.Single());
        await main.ScanTask.WaitAsync(hangLimit);

        var results = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.Contains(results.Root.Children, child => child.IsSynthetic && child.Category == FileCategory.FreeSpace && child.Size == DriveFree);
        Assert.Equal(TreeBytes, results.ScannedBytes);
        Assert.Equal(0, scanner.Calls);
    }

    [Fact]
    public async Task Home_AfterOpeningASavedScan_KeepsItsRowInPlace()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-3), TreeBytes);
        history.Seed(OtherDriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        var main = await CreateMainAsync(CreateDrives(DriveRoot, OtherDriveRoot));
        var before = main.Start.Rows.Select(row => row.Root).ToList();

        await OpenSavedAsync(main, DriveRoot);
        main.GoHomeCommand.Execute(null);

        var after = main.Start.Rows;
        Assert.Equal(new[] { DriveRoot, OtherDriveRoot }, before);
        Assert.Equal(before, after.Select(row => row.Root));
        Assert.StartsWith("Scanned 3 d ago", after[0].ScannedText);
    }

    [Fact]
    public async Task Rescan_OfAReopenedSavedScan_ScansAndOffersGrowthSinceTheSnapshot()
    {
        var savedAt = clock.GetUtcNow().AddDays(-2);
        history.Seed(DriveRoot, savedAt, TreeBytes);
        var main = await CreateMainAsync();
        var reopened = await OpenSavedAsync(main, DriveRoot);

        main.RescanCommand.Execute(null);
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await main.ScanTask.WaitAsync(hangLimit);

        var entry = store.Find(DriveRoot)!;
        Assert.Equal(1, scanner.Calls);
        Assert.Equal(ScanningEstimateBasis.ForRescan(TreeBytes, TreeFiles), scanning.Basis);
        Assert.Same(entry.Results, main.CurrentScreen);
        Assert.True(main.IsGrowthAvailable);
        Assert.Equal(savedAt, entry.Growth!.Growth!.PreviousScannedAt);
        Assert.True(reopened.IsDisposed);
    }

    [Fact]
    public async Task Open_OfASavedScanDeletedSinceHomeListedIt_ScansInstead()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        var immediate = new ImmediateScanner();
        var main = ViewModelTestMain.Create(immediate, dialogs, CreateDrives(DriveRoot), store, history, clock);
        await main.Start.RefreshTask.WaitAsync(hangLimit);
        var row = FindRow(main, DriveRoot);
        history.Clear();

        main.Start.OpenCommand.Execute(row);
        await main.ScanTask.WaitAsync(hangLimit);

        var results = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.Equal(1, history.LoadCalls);
        Assert.Equal(1, immediate.Calls);
        Assert.Same(results, store.Find(DriveRoot)!.Results);
        Assert.Empty(dialogs.Errors);
    }

    [Theory]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(EndOfStreamException))]
    [InlineData(typeof(FormatException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task Open_OfAnUnreadableSavedScan_ShowsTheErrorAndStaysHome(Type failureType)
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        history.LoadFailure = (Exception)Activator.CreateInstance(failureType, UnreadableMessage)!;
        var main = await CreateMainAsync();
        var driveStatus = main.Start.StatusText;

        main.Start.OpenCommand.Execute(FindRow(main, DriveRoot));
        await main.ScanTask.WaitAsync(hangLimit);

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Equal(new[] { UnreadableMessage }, dialogs.Errors);
        Assert.Equal(0, scanner.Calls);
        Assert.Empty(store.Entries);
        Assert.Equal(driveStatus, main.Start.StatusText);
        Assert.True(main.RescanPathCommand.CanExecute(DriveRoot));
        Assert.True(FindRow(main, DriveRoot).IsScanned);
    }

    [Fact]
    public async Task Commands_WhileASavedScanLoads_AreDisabled_AndHomeSaysWhatItOpens()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        var main = await CreateMainAsync();
        var drive = main.Start.Rows[0];
        main.OpenSettingsCommand.Execute(null);
        var settings = Assert.IsType<SettingsViewModel>(main.Dialog);
        main.CloseDialogCommand.Execute(null);
        history.HoldSnapshots();

        main.Start.OpenCommand.Execute(drive);
        var status = main.Start.StatusText;
        var openEnabled = main.OpenPathCommand.CanExecute(OtherFolderPath);
        var rescanEnabled = main.RescanPathCommand.CanExecute(DriveRoot);
        var rowOpenEnabled = main.Start.OpenCommand.CanExecute(drive);
        var rowRescanEnabled = main.Start.RescanCommand.CanExecute(drive);
        var pickEnabled = main.Start.ScanFolderCommand.CanExecute(null);
        var clearEnabled = settings.ClearScanHistoryCommand.CanExecute(null);
        history.ReleaseSnapshots();
        await main.ScanTask.WaitAsync(hangLimit);

        Assert.Equal(string.Format(CultureInfo.CurrentCulture, StartViewModel.OpeningSavedStatusFormat, DriveRoot), status);
        Assert.False(openEnabled);
        Assert.False(rescanEnabled);
        Assert.False(rowOpenEnabled);
        Assert.False(rowRescanEnabled);
        Assert.False(pickEnabled);
        Assert.False(clearEnabled);
        Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.True(main.RescanPathCommand.CanExecute(DriveRoot));
        Assert.True(settings.ClearScanHistoryCommand.CanExecute(null));
    }

    [Fact]
    public async Task ClearScanHistory_DropsSavedRowsAtOnce_AndTheyDoNotComeBack()
    {
        history.Seed(DriveRoot, clock.GetUtcNow().AddDays(-1), TreeBytes);
        var main = await CreateMainAsync();
        var scannedBefore = main.Start.Rows.Single().IsScanned;
        main.OpenSettingsCommand.Execute(null);
        var settings = Assert.IsType<SettingsViewModel>(main.Dialog);
        history.HoldSnapshots();

        settings.ClearScanHistoryCommand.Execute(null);
        var rowsAtOnce = main.Start.Rows;
        history.ReleaseSnapshots();
        await main.HistoryClearTask.WaitAsync(hangLimit);
        await main.Start.RefreshTask.WaitAsync(hangLimit);

        Assert.True(scannedBefore);
        Assert.False(Assert.IsType<StartDriveViewModel>(Assert.Single(rowsAtOnce)).IsScanned);
        Assert.False(Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows)).IsScanned);
        Assert.Equal(1, history.ClearCalls);
        Assert.Empty(dialogs.Errors);
    }

    private Task<MainViewModel> CreateMainAsync()
    {
        return CreateMainAsync(CreateDrives(DriveRoot));
    }

    private async Task<MainViewModel> CreateMainAsync(IDriveService drives)
    {
        var main = ViewModelTestMain.Create(scanner, dialogs, drives, store, history, clock);
        await main.Start.RefreshTask.WaitAsync(hangLimit);
        return main;
    }

    private static ViewModelTestFixedDrives CreateDrives(params string[] roots)
    {
        return new ViewModelTestFixedDrives(roots.Select(root => new DriveEntry(root, "Data", DriveTotal, DriveFree, "Fixed")).ToList());
    }

    private static StartLocationViewModel FindRow(MainViewModel main, string path)
    {
        return main.Start.Rows.Single(row => row.Root == path);
    }

    private static async Task<ResultsViewModel> OpenSavedAsync(MainViewModel main, string path)
    {
        main.Start.OpenCommand.Execute(FindRow(main, path));
        await main.ScanTask.WaitAsync(hangLimit);
        return Assert.IsType<ResultsViewModel>(main.CurrentScreen);
    }

    /// <summary>Finishes every scan at once, so a scan started after an await needs no step from the test.</summary>
    private sealed class ImmediateScanner : IDiskScanner
    {
        public int Calls { get; private set; }

        public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(ViewModelTestMain.CreateTree(path));
        }
    }
}
