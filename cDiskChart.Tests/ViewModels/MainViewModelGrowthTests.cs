using System.Globalization;
using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.Scanning;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelGrowthTests
{
    private const string DriveRoot = @"X:\";
    private const string DiskFullMessage = "There is not enough space on the disk.";
    private const string ScannedFolderName = "scanned";
    private const string HistoryFolderName = "history";
    private const string ReportPath = @"Docs\report.pdf";
    private const string ClipPath = @"Media\clip.mp4";
    private const string NewFilePath = @"Media\new.bin";
    private const string LockedMessage = "The process cannot access the file because it is being used by another process.";

    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ResultsStore store = new();
    private readonly ViewModelTestHistory history = new();
    private readonly ViewModelTestClock clock = new();

    [Fact]
    public async Task FirstScan_OfALocation_HasNoGrowthView()
    {
        var main = await CreateMainAsync();

        await OpenAndScanAsync(main, DriveRoot);

        Assert.False(main.IsGrowthAvailable);
        Assert.True(main.IsUsageShown);
        Assert.False(main.IsGrowthShown);
        Assert.False(main.ShowGrowthCommand.CanExecute(null));
        Assert.True(main.ShowUsageCommand.CanExecute(null));
        Assert.Equal(MainViewModel.NoGrowthToolTip, main.GrowthToolTip);
        Assert.Null(store.Find(DriveRoot)!.Growth);
    }

    [Fact]
    public async Task Rescan_WithAnEarlierScan_OffersGrowth_AndTheSwitchShowsEitherView()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        var firstScannedAt = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromHours(2));
        var usage = await RescanAsync(main);
        var entry = store.Find(DriveRoot)!;
        var tooltip = main.GrowthToolTip;
        var changed = new List<string?>();
        main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        main.ShowGrowthCommand.Execute(null);
        var growth = main.Results;
        var growthShown = main.IsGrowthShown;
        main.ShowUsageCommand.Execute(null);

        Assert.Same(entry.Results, usage);
        Assert.Same(entry.Growth, growth);
        Assert.True(growth!.IsGrowth);
        Assert.True(growthShown);
        Assert.Equal(ViewModelTestHistory.GrowthBytes, growth.Root.Size);
        Assert.Equal(firstScannedAt, growth.Growth!.PreviousScannedAt);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, MainViewModel.GrowthToolTipFormat, firstScannedAt.ToLocalTime()), tooltip);
        Assert.Same(usage, main.Results);
        Assert.True(main.IsUsageShown);
        Assert.True(main.IsGrowthAvailable);
        Assert.Contains(nameof(MainViewModel.IsGrowthShown), changed);
        Assert.Contains(nameof(MainViewModel.IsUsageShown), changed);
    }

    [Fact]
    public async Task Shortcuts_ActOnWhicheverViewIsShown()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        var usage = await RescanAsync(main);
        usage.SelectedNode = usage.Root.Children[0];
        var deleteInUsage = main.DeleteSelectionCommand.CanExecute(null);

        main.ShowGrowthCommand.Execute(null);
        var growth = main.Results!;
        growth.SelectedNode = growth.Root.Children[0];

        Assert.True(deleteInUsage);
        Assert.False(main.DeleteSelectionCommand.CanExecute(null));
        Assert.False(main.AddSelectionToCollectorCommand.CanExecute(null));
        Assert.True(main.ExportCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task Reopen_OfAKeptResult_StartsInUsageAndKeepsItsGrowth()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        await RescanAsync(main);
        main.ShowGrowthCommand.Execute(null);
        main.GoHomeCommand.Execute(null);
        var availableAtHome = main.IsGrowthAvailable;
        var growthShownAtHome = main.IsGrowthShown;

        main.OpenPathCommand.Execute(DriveRoot);
        await main.ScanTask;
        var entry = store.Find(DriveRoot)!;
        var reopened = main.CurrentScreen;
        main.ShowGrowthCommand.Execute(null);

        Assert.False(availableAtHome);
        Assert.False(growthShownAtHome);
        Assert.Same(entry.Results, reopened);
        Assert.Same(entry.Growth, main.CurrentScreen);
        Assert.Equal(2, scanner.Calls);
    }

    [Fact]
    public async Task Rescan_FromTheGrowthView_RescansTheSameRootAndOpensInUsage()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        await RescanAsync(main);
        var replaced = store.Find(DriveRoot)!;
        main.ShowGrowthCommand.Execute(null);

        main.RescanCommand.Execute(null);
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await main.ScanTask;

        var entry = store.Find(DriveRoot)!;
        Assert.Equal(DriveRoot, scanning.RootPath);
        Assert.Same(entry.Results, main.CurrentScreen);
        Assert.True(main.IsUsageShown);
        Assert.NotNull(entry.Growth);
        Assert.True(replaced.Results.IsDisposed);
        Assert.True(replaced.Growth!.IsDisposed);
        Assert.Single(store.Entries);
    }

    [Fact]
    public async Task Rescan_FromTheGrowthView_ThatIsCanceled_StaysHomeAndKeepsTheGrowthView()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        await RescanAsync(main);
        main.ShowGrowthCommand.Execute(null);
        var growth = main.Results;

        main.RescanCommand.Execute(null);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;

        Assert.Same(main.Start, main.CurrentScreen);
        Assert.False(main.IsGrowthShown);
        Assert.Same(growth, store.Find(DriveRoot)!.Growth);
        Assert.False(growth!.IsDisposed);
    }

    [Fact]
    public async Task Cancel_WhileComparing_StaysHomeAndKeepsTheOldResult()
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, DriveRoot);
        history.Hold();

        main.RescanCommand.Execute(null);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await history.CompareStarted;
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        var phase = scanning.PhaseText;
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);

        Assert.Equal(ScanningViewModel.ComparingPhase, phase);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Same(first, store.Find(DriveRoot)!.Results);
        Assert.False(first.IsDisposed);
        Assert.False(main.IsScanning);
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public async Task Cancel_WhileAComparisonIgnoresIt_LeavesAtOnce_AndItsLateResultIsDropped()
    {
        var main = await CreateMainAsync();
        history.IgnoresCancellation = true;
        history.Hold();

        main.OpenPathCommand.Execute(DriveRoot);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await history.CompareStarted;
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);
        var screenAfterCancel = main.CurrentScreen;
        history.Release();
        await history.CompareFinished;

        Assert.Same(main.Start, screenAfterCancel);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Null(store.Find(DriveRoot));
        Assert.False(main.IsScanning);
        Assert.Equal(1, history.CompareCalls);
    }

    [Fact]
    public async Task Cancel_DuringAScanThatIgnoresCancellation_StillLeavesTheScanningScreen()
    {
        var stubborn = new StubbornScanner();
        var main = ViewModelTestMain.Create(stubborn, dialogs, new ViewModelTestDrives(), store, history, clock);
        await main.Start.RefreshTask;

        main.OpenPathCommand.Execute(DriveRoot);
        main.Start.ShowScanDetailsCommand.Execute(null);
        var scanningBeforeCancel = main.CurrentScreen;
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);
        stubborn.Complete(ViewModelTestMain.CreateTree(DriveRoot));

        Assert.IsType<ScanningViewModel>(scanningBeforeCancel);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.False(main.IsScanning);
        Assert.Null(main.ActiveScan);
        Assert.Null(store.Find(DriveRoot));
        Assert.Equal(0, history.CompareCalls);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task HistoryFailure_ShowsTheResultsWithoutGrowthAndReportsItOnce(Type failureType)
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, DriveRoot);
        history.CompareFailure = (Exception)Activator.CreateInstance(failureType, DiskFullMessage)!;

        var second = await RescanAsync(main);

        var entry = store.Find(DriveRoot)!;
        Assert.Same(entry.Results, second);
        Assert.True(first.IsDisposed);
        Assert.Null(entry.Growth);
        Assert.False(main.IsGrowthAvailable);
        Assert.Equal(new[] { DiskFullMessage }, dialogs.Errors);
    }

    [Fact]
    public async Task ClearScanHistory_AlsoClearsTheSavedScans()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        var usage = await RescanAsync(main);
        main.ShowGrowthCommand.Execute(null);
        var growth = main.Results!;
        main.OpenSettingsCommand.Execute(null);
        var settings = Assert.IsType<SettingsViewModel>(main.Dialog);

        settings.ClearScanHistoryCommand.Execute(null);
        await main.HistoryClearTask;
        var availableAfterClear = main.IsGrowthAvailable;
        main.CloseDialogCommand.Execute(null);
        await OpenAndScanAsync(main, DriveRoot);

        Assert.Equal(1, history.ClearCalls);
        Assert.False(availableAfterClear);
        Assert.True(usage.IsDisposed);
        Assert.True(growth.IsDisposed);
        Assert.False(main.IsGrowthAvailable);
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public async Task ClearScanHistory_ThatCannotDeleteTheSavedScans_ReportsIt()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        history.ClearFailure = new IOException(LockedMessage);
        main.OpenSettingsCommand.Execute(null);
        var settings = Assert.IsType<SettingsViewModel>(main.Dialog);

        settings.ClearScanHistoryCommand.Execute(null);
        await main.HistoryClearTask;

        Assert.Equal(new[] { LockedMessage }, dialogs.Errors);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task SwitchCommands_WhileADialogIsOpen_AreDisabledAndDoNothing()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        var usage = await RescanAsync(main);

        main.OpenAboutCommand.Execute(null);
        var usageEnabled = main.ShowUsageCommand.CanExecute(null);
        var growthEnabled = main.ShowGrowthCommand.CanExecute(null);
        main.ShowGrowthCommand.Execute(null);
        var shownWithDialog = main.CurrentScreen;
        main.CloseDialogCommand.Execute(null);

        Assert.False(usageEnabled);
        Assert.False(growthEnabled);
        Assert.Same(usage, shownWithDialog);
        Assert.True(main.ShowUsageCommand.CanExecute(null));
        Assert.True(main.ShowGrowthCommand.CanExecute(null));
    }

    [Fact]
    public async Task TwoRealScans_OfAFolder_SaveNoSnapshotAndOfferNoGrowth()
    {
        const int ReportBytes = 4000;
        const int ClipBytes = 9000;
        const int NewFileBytes = 2200;
        using var directory = new ScanTestDirectory();
        var rootPath = directory.CreateDirectory(ScannedFolderName);
        directory.CreateFile(Path.Combine(ScannedFolderName, ReportPath), ReportBytes);
        directory.CreateFile(Path.Combine(ScannedFolderName, ClipPath), ClipBytes);
        var historyPath = directory.GetPath(HistoryFolderName);
        var realHistory = new ScanHistoryStore(historyPath);
        var main = ViewModelTestMain.Create(new DiskScanner(), dialogs, new ViewModelTestDrives(), store, realHistory, clock);
        await main.Start.RefreshTask;

        main.OpenPathCommand.Execute(rootPath);
        await main.ScanTask.WaitAsync(hangLimit);
        var availableAfterFirstScan = main.IsGrowthAvailable;
        directory.CreateFile(Path.Combine(ScannedFolderName, NewFilePath), NewFileBytes);
        clock.Advance(TimeSpan.FromMinutes(30));
        main.RescanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);

        var usage = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.False(availableAfterFirstScan);
        Assert.False(main.IsGrowthAvailable);
        Assert.Equal(ReportBytes + ClipBytes + NewFileBytes, usage.Root.Size);
        Assert.False(Directory.Exists(historyPath));
        Assert.Empty(realHistory.ListSaved());
        Assert.Empty(store.Entries);
        Assert.Empty(dialogs.Errors);
    }

    private async Task<MainViewModel> CreateMainAsync()
    {
        var main = ViewModelTestMain.Create(scanner, dialogs, new ViewModelTestDrives(), store, history, clock);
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

    private async Task<ResultsViewModel> RescanAsync(MainViewModel main)
    {
        main.RescanCommand.Execute(null);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await main.ScanTask.WaitAsync(hangLimit);
        return Assert.IsType<ResultsViewModel>(main.CurrentScreen);
    }

    /// <summary>Never finishes on its own and ignores cancellation, like workers stuck on slow media.</summary>
    private sealed class StubbornScanner : IDiskScanner
    {
        private readonly TaskCompletionSource<FileNode> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
        {
            return completion.Task;
        }

        public void Complete(FileNode root)
        {
            completion.SetResult(root);
        }
    }
}
