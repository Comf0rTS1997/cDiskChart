using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelKeptResultsTests
{
    private const string FolderPath = @"X:\Data";
    private const string OtherFolderPath = @"X:\Other";
    private const string DriveRoot = @"Y:\";
    private const long DriveTotal = 1000;
    private const long DriveFree = 200;
    private const string IoFailureMessage = "The device is not ready.";
    private const string ExportPath = @"X:\export.csv";
    private const long TreeBytes = 14_000;
    private const long TreeFiles = 3;

    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ResultsStore store = new();
    private readonly ViewModelTestClock clock = new();

    [Fact]
    public async Task Open_OfANewDrive_ScansAndKeepsTheResult()
    {
        var main = await CreateMainAsync();

        var results = await OpenAndScanAsync(main, DriveRoot);

        Assert.Same(results, main.CurrentScreen);
        Assert.Same(results, store.Find(DriveRoot)!.Results);
        Assert.Equal(1, scanner.Calls);
    }

    [Fact]
    public async Task Open_OfAKeptDrive_ReopensWithoutScanningAndRestoresTheView()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, DriveRoot);
        var docs = results.Root.Children.Single(child => child.Name == "Docs");
        results.ToggleCategoryCommand.Execute(results.Legend.First());
        results.NavigateToCommand.Execute(docs);
        results.Collector.Add(docs.Children[0]);
        main.GoHomeCommand.Execute(null);

        main.OpenPathCommand.Execute(@"y:\");
        await main.ScanTask;

        Assert.Equal(1, scanner.Calls);
        Assert.Same(results, main.CurrentScreen);
        Assert.Same(docs, results.CurrentNode);
        Assert.True(results.BackCommand.CanExecute(null));
        Assert.Single(results.Collector.Items);
        Assert.True(results.IsFiltered);
    }

    [Fact]
    public async Task Rescan_ThatSucceeds_ReplacesTheKeptResult()
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, DriveRoot);

        main.RescanCommand.Execute(null);
        scanner.Complete(ViewModelTestMain.CreateTree(DriveRoot));
        await main.ScanTask;

        var second = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.NotSame(first, second);
        Assert.Same(second, store.Find(DriveRoot)!.Results);
        Assert.Single(store.Entries);
    }

    [Fact]
    public async Task Rescan_ThatIsCanceled_KeepsTheOldResultAndStaysHome()
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, DriveRoot);

        main.RescanCommand.Execute(null);
        var shownWhileScanning = main.CurrentScreen;
        Assert.NotNull(main.ActiveScan);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;

        Assert.Same(main.Start, shownWhileScanning);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Same(first, store.Find(DriveRoot)!.Results);
        Assert.False(first.IsDisposed);
    }

    [Fact]
    public async Task Rescan_ThatFails_KeepsTheOldResultAndShowsTheError()
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, DriveRoot);
        main.GoHomeCommand.Execute(null);

        main.Start.RescanCommand.Execute(main.Start.Rows.OfType<StartDriveViewModel>().Single());
        scanner.Fail(new IOException(IoFailureMessage));
        await main.ScanTask;

        Assert.IsType<StartViewModel>(main.CurrentScreen);
        Assert.Same(first, store.Find(DriveRoot)!.Results);
        Assert.Equal(new[] { IoFailureMessage }, dialogs.Errors);
    }

    [Fact]
    public async Task ScanThisFolder_OfAFolderScannedBefore_ScansItAgain()
    {
        var main = await CreateMainAsync();
        var sub = await OpenAndScanAsync(main, FolderPath + @"\Docs");
        var parent = await OpenAndScanAsync(main, FolderPath);
        var docs = parent.Root.Children.Single(child => child.Name == "Docs");

        parent.Actions.ScanFolderCommand.Execute(docs);
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        await CancelAsync(main);

        Assert.Equal(3, scanner.Calls);
        Assert.Equal(docs.FullPath, scanning.RootPath);
        Assert.True(sub.IsDisposed);
        Assert.True(parent.IsDisposed);
        Assert.Same(main.Start, main.CurrentScreen);
    }

    [Fact]
    public async Task Open_OfAFolderScannedBefore_ScansItAgainWithARoughEstimate()
    {
        var main = await CreateMainAsync();
        var first = await OpenAndScanAsync(main, FolderPath);
        main.GoHomeCommand.Execute(null);

        main.OpenPathCommand.Execute(FolderPath);
        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        scanner.Complete(ViewModelTestMain.CreateTree(FolderPath));
        await main.ScanTask;

        var second = Assert.IsType<ResultsViewModel>(main.CurrentScreen);
        Assert.Equal(2, scanner.Calls);
        Assert.Equal(ScanningEstimateBasis.ForFolder(), scanning.Basis);
        Assert.NotSame(first, second);
        Assert.True(first.IsDisposed);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task FolderResult_StaysUndisposedWhileShown_AndGoHomeDisposesIt()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, FolderPath);
        main.ShowUsageCommand.Execute(null);
        var disposedWhileShown = results.IsDisposed;

        main.GoHomeCommand.Execute(null);

        Assert.False(disposedWhileShown);
        Assert.True(results.IsDisposed);
        Assert.Same(main.Start, main.CurrentScreen);
        Assert.Null(store.Find(FolderPath));
    }

    [Fact]
    public async Task FolderResult_IsDisposedWhenTheNextScanBegins()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, FolderPath);

        main.OpenPathCommand.Execute(OtherFolderPath);
        var disposedOnceScanning = results.IsDisposed;
        await CancelAsync(main);

        Assert.True(disposedOnceScanning);
        Assert.Same(main.Start, main.CurrentScreen);
    }

    [Fact]
    public async Task FolderResult_IsDisposedWhenAKeptResultIsShownOverIt()
    {
        var main = await CreateMainAsync();
        var drive = await OpenAndScanAsync(main, DriveRoot);
        var folder = await OpenAndScanAsync(main, FolderPath);

        main.OpenPathCommand.Execute(DriveRoot);
        await main.ScanTask;

        Assert.Same(drive, main.CurrentScreen);
        Assert.True(folder.IsDisposed);
        Assert.False(drive.IsDisposed);
        Assert.Equal(2, scanner.Calls);
    }

    [Fact]
    public async Task FolderResult_WhileAnExportReadsIt_CanNeitherBeLeftNorDisposed()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, FolderPath);
        var docs = results.Root.Children.Single(child => child.Name == "Docs");
        var exporter = new HeldExporter();
        var export = results.ExportAsync(exporter, ExportPath);
        await exporter.Started.WaitAsync(hangLimit);

        var openEnabled = main.OpenPathCommand.CanExecute(OtherFolderPath);
        main.GoHomeCommand.Execute(null);
        main.OpenPathCommand.Execute(OtherFolderPath);
        results.Actions.ScanFolderCommand.Execute(docs);
        var shownWhileBusy = main.CurrentScreen;
        var disposedWhileBusy = results.IsDisposed;
        exporter.Release();
        await export.WaitAsync(hangLimit);

        Assert.False(openEnabled);
        Assert.Same(results, shownWhileBusy);
        Assert.False(disposedWhileBusy);
        Assert.Equal(1, scanner.Calls);
        Assert.True(main.OpenPathCommand.CanExecute(OtherFolderPath));
    }

    [Fact]
    public async Task Rescan_MeasuresProgressAgainstThePreviousResult()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);

        main.RescanCommand.Execute(null);

        var scanning = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        Assert.Equal(new ScanningEstimateBasis(ScanningEstimateKind.PreviousScan, TreeBytes, TreeFiles), scanning.Basis);
        Assert.Equal(ScanningFormat.DescribeBasis(scanning.Basis), scanning.BasisText);
        Assert.False(scanning.IsApproximate);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;
    }

    [Fact]
    public async Task DriveScan_MeasuresProgressAgainstUsedSpace_AndFolderScanIsApproximate()
    {
        var main = await CreateMainAsync();

        main.Start.OpenCommand.Execute(main.Start.Rows.Single());
        var driveScan = Assert.IsType<ScanningViewModel>(main.ActiveScan);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;
        main.OpenPathCommand.Execute(FolderPath);
        var folderScan = Assert.IsType<ScanningViewModel>(main.ActiveScan);

        Assert.Equal(ScanningEstimateBasis.ForDrive(DriveTotal, DriveFree), driveScan.Basis);
        Assert.Equal(DriveTotal - DriveFree, driveScan.Basis.ExpectedBytes);
        Assert.Equal(ScanningFormat.DescribeBasis(driveScan.Basis), driveScan.BasisText);
        Assert.Equal(ScanningEstimateBasis.ForFolder(), folderScan.Basis);
        Assert.True(folderScan.IsApproximate);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;
    }

    [Fact]
    public async Task Home_ShowsTheScannedDriveRowButNoFolderRow()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        await OpenAndScanAsync(main, FolderPath);
        clock.Advance(TimeSpan.FromMinutes(5));

        main.GoHomeCommand.Execute(null);

        var drive = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.True(drive.IsScanned);
        Assert.StartsWith("Scanned 5 min ago", drive.ScannedText);
        Assert.True(drive.IsNearlyFull);
    }

    [Fact]
    public async Task Home_RefreshAges_RewordsTheScannedNoteInPlace()
    {
        var main = await CreateMainAsync();
        await OpenAndScanAsync(main, DriveRoot);
        main.GoHomeCommand.Execute(null);
        await main.Start.RefreshTask;
        var drive = main.Start.Rows.OfType<StartDriveViewModel>().Single();
        var justScanned = drive.ScannedText;
        var changed = new List<string?>();
        drive.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        clock.Advance(TimeSpan.FromMinutes(2));
        main.Start.RefreshAges();

        Assert.StartsWith("Scanned just now", justScanned);
        Assert.StartsWith("Scanned 2 min ago", drive.ScannedText);
        Assert.Equal(new[] { nameof(StartLocationViewModel.ScannedText) }, changed);
        Assert.Same(drive, main.Start.Rows.OfType<StartDriveViewModel>().Single());
    }

    [Fact]
    public async Task KeptResults_BeyondTheCap_EvictTheOldestAndItsHomeRowRevertsToScan()
    {
        var drives = ViewModelTestFixedDrives.Lettered(ResultsStore.Capacity + 1, DriveTotal, DriveFree);
        var roots = drives.GetDrives().Select(drive => drive.Root).ToList();
        var main = await CreateMainAsync(drives);
        var oldest = await OpenAndScanAsync(main, roots[0]);
        foreach (var root in roots.Skip(1))
        {
            await OpenAndScanAsync(main, root);
        }

        main.GoHomeCommand.Execute(null);

        Assert.True(oldest.IsDisposed);
        Assert.False(main.Start.Rows[0].IsScanned);
        Assert.Equal(ResultsStore.Capacity, main.Start.Rows.Skip(1).Count(row => row.IsScanned));
    }

    [Fact]
    public async Task ReopenedResult_OnScreen_IsNotEvictedByTheNextScan()
    {
        var drives = ViewModelTestFixedDrives.Lettered(ResultsStore.Capacity + 1, DriveTotal, DriveFree);
        var roots = drives.GetDrives().Select(drive => drive.Root).ToList();
        var main = await CreateMainAsync(drives);
        var first = await OpenAndScanAsync(main, roots[0]);
        foreach (var root in roots.Skip(1).Take(ResultsStore.Capacity - 1))
        {
            await OpenAndScanAsync(main, root);
        }

        main.OpenPathCommand.Execute(roots[0]);
        await main.ScanTask;
        await OpenAndScanAsync(main, roots[^1]);

        Assert.False(first.IsDisposed);
        Assert.Null(store.Find(roots[1]));
    }

    private Task<MainViewModel> CreateMainAsync()
    {
        return CreateMainAsync(new ViewModelTestFixedDrives(new[] { new DriveEntry(DriveRoot, "Data", DriveTotal, DriveFree, "Fixed") }));
    }

    private async Task<MainViewModel> CreateMainAsync(IDriveService drives)
    {
        var main = ViewModelTestMain.Create(scanner, dialogs, drives, store, clock);
        await main.Start.RefreshTask;
        return main;
    }

    private async Task<ResultsViewModel> OpenAndScanAsync(MainViewModel main, string path)
    {
        main.OpenPathCommand.Execute(path);
        scanner.Complete(ViewModelTestMain.CreateTree(path));
        await main.ScanTask;
        return Assert.IsType<ResultsViewModel>(main.CurrentScreen);
    }

    private static async Task CancelAsync(MainViewModel main)
    {
        main.CancelScanCommand.Execute(null);
        await main.ScanTask.WaitAsync(hangLimit);
    }

    /// <summary>Holds the export until released, so a test can act while the result is busy.</summary>
    private sealed class HeldExporter : ICsvExportService
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim released = new();

        public Task Started => started.Task;

        public void Release()
        {
            released.Set();
        }

        public void Export(FileNode root, string filePath)
        {
            started.TrySetResult();
            released.Wait(hangLimit);
        }

        public void Export(FileNode scope, IEnumerable<FileNode> nodes, string filePath)
        {
            Export(scope, filePath);
        }
    }
}
