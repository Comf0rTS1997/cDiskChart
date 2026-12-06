using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using cDiskChart.History;
using cDiskChart.Mvvm;
using cDiskChart.Services;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>Rows hand their path to shared open and rescan commands, so drives and folders act alike.</summary>
public sealed class StartViewModel : ScreenViewModel
{
    internal const string OpeningSavedStatusFormat = "Opening saved scan of {0}…";

    private const string PickFolderTitle = "Choose a folder to analyze";
    private const string LoadingStatus = "Looking for drives…";
    private const string ReadyStatusFormat = "{0} drive(s) ready";
    private const string DrivesTitle = "Drives";
    private const string SavedNotListedTitle = "Saved scans not listed";

    /// <summary>Ages read in minutes, so refreshing twice a minute keeps them right without busy work.</summary>
    public static readonly TimeSpan AgeRefreshInterval = TimeSpan.FromSeconds(30);

    private readonly IDriveService driveService;
    private readonly IDialogService dialogs;
    private readonly IElevationService elevation;
    private readonly IResultsStore store;
    private readonly IScanHistoryStore history;
    private readonly TimeProvider clock;
    private readonly ICommand openPathCommand;
    private IReadOnlyList<DriveEntry> drives = Array.Empty<DriveEntry>();
    private IReadOnlyList<ScanHistorySavedScan> savedScans = Array.Empty<ScanHistorySavedScan>();
    private IReadOnlyList<StartLocationViewModel> rows = Array.Empty<StartLocationViewModel>();
    private readonly MvvmAsyncCommand refreshCommand;
    private ScanningViewModel? activeScan;
    private string? openingPath;
    private Task savedClear = Task.CompletedTask;
    private string driveStatus = string.Empty;
    private bool isElevationNoticeVisible;

    public StartViewModel(
        IDriveService driveService,
        IDialogService dialogs,
        IElevationService elevation,
        IResultsStore store,
        IScanHistoryStore history,
        TimeProvider clock,
        ICommand openPathCommand,
        ICommand rescanPathCommand,
        ICommand showScanDetailsCommand)
    {
        this.driveService = driveService;
        this.dialogs = dialogs;
        this.elevation = elevation;
        this.store = store;
        this.history = history;
        this.clock = clock;
        this.openPathCommand = openPathCommand;
        isElevationNoticeVisible = !elevation.IsElevated;
        refreshCommand = new MvvmAsyncCommand(RefreshAsync);
        OpenCommand = new MvvmRelayCommand<StartLocationViewModel>(row => openPathCommand.Execute(row.Root), row => activeScan is null && openPathCommand.CanExecute(row.Root));
        RescanCommand = new MvvmRelayCommand<StartLocationViewModel>(row => rescanPathCommand.Execute(row.Root), row => activeScan is null && rescanPathCommand.CanExecute(row.Root));
        ScanFolderCommand = new MvvmRelayCommand(PickAndOpenFolder, CanPickFolder);
        ScanDroppedFolderCommand = new MvvmRelayCommand<string>(folder => openPathCommand.Execute(folder), folder => activeScan is null && openPathCommand.CanExecute(folder));
        ShowScanDetailsCommand = showScanDetailsCommand;
        RestartAsAdminCommand = new MvvmRelayCommand(RestartAsAdmin);
        DismissElevationNoticeCommand = new MvvmRelayCommand(() => IsElevationNoticeVisible = false);
    }

    public override string PageTitle => DrivesTitle;

    /// <summary>One row per drive, then the folder being scanned, if any; folder scans are neither kept nor saved.</summary>
    public IReadOnlyList<StartLocationViewModel> Rows
    {
        get => rows;
        private set => SetProperty(ref rows, value, nameof(Rows));
    }

    public ICommand RefreshCommand => refreshCommand;

    public ICommand OpenCommand { get; }

    public ICommand RescanCommand { get; }

    public ICommand ScanFolderCommand { get; }

    /// <summary>A folder dropped from Explorer already names its path, so it opens like a picked folder without the picker.</summary>
    public ICommand ScanDroppedFolderCommand { get; }

    /// <summary>Opens the detail screen of the running scan.</summary>
    public ICommand ShowScanDetailsCommand { get; }

    /// <summary>Without elevation protected folders read as skipped, so home says so until dismissed.</summary>
    public bool IsElevationNoticeVisible
    {
        get => isElevationNoticeVisible;
        private set => SetProperty(ref isElevationNoticeVisible, value, nameof(IsElevationNoticeVisible));
    }

    public ICommand RestartAsAdminCommand { get; }

    public ICommand DismissElevationNoticeCommand { get; }

    /// <summary>The latest drive query; tests await it instead of polling.</summary>
    internal Task RefreshTask => refreshCommand.LastRun;

    /// <summary>Lets a drive scan measure its progress against the drive's used space.</summary>
    public DriveEntry? FindDrive(string path)
    {
        var key = ResultsStore.NormalizeKey(path);
        return drives.FirstOrDefault(drive => string.Equals(ResultsStore.NormalizeKey(drive.Root), key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Lets an open rebuild a drive's saved scan instead of scanning it again; only drives are listed.</summary>
    public ScanHistorySavedScan? FindSaved(string path)
    {
        var key = ResultsStore.NormalizeKey(path);
        return savedScans.FirstOrDefault(saved => string.Equals(ResultsStore.NormalizeKey(saved.RootPath), key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Cheap and synchronous, so returning home shows the scanned state at once.</summary>
    public void RebuildRows()
    {
        var now = clock.GetUtcNow();
        var scans = CollectScans();
        var scansByKey = scans.ToDictionary(scan => scan.Key, scan => scan.Info, StringComparer.OrdinalIgnoreCase);
        var driveRows = drives.Select(drive => (StartLocationViewModel)new StartDriveViewModel(drive, scansByKey.GetValueOrDefault(ResultsStore.NormalizeKey(drive.Root)), now));
        Rows = WithActiveScan(driveRows.ToList(), now);
    }

    /// <summary>Drops saved rows at once; listings wait for the deletion, so none can bring them back.</summary>
    internal void ForgetSavedScans(Task clear)
    {
        savedClear = clear;
        savedScans = Array.Empty<ScanHistorySavedScan>();
    }

    /// <summary>Home stays shown while a saved scan is rebuilt, so its status says what it waits for.</summary>
    internal void AttachOpening(string path)
    {
        openingPath = path;
        ShowStatus();
    }

    internal void DetachOpening()
    {
        openingPath = null;
        ShowStatus();
    }

    /// <summary>Attaches in place when the location has a row, so that row's controls can animate instead of being rebuilt.</summary>
    internal void AttachScan(ScanningViewModel scan)
    {
        activeScan = scan;
        scan.PropertyChanged += OnActiveScanPropertyChanged;
        Rows = WithActiveScan(rows, clock.GetUtcNow());
        ShowStatus();
    }

    /// <summary>A temporary row goes with its scan, since only drives have lasting rows.</summary>
    internal void DetachScan()
    {
        var scan = activeScan;
        if (scan is null)
        {
            return;
        }

        var row = FindRow(rows, scan.RootPath);
        scan.PropertyChanged -= OnActiveScanPropertyChanged;
        activeScan = null;
        ShowStatus();
        if (row is null)
        {
            return;
        }

        row.DetachScan();
        if (IsTemporary(row))
        {
            RebuildRows();
        }
    }

    /// <summary>Called by the home view every AgeRefreshInterval while it is shown.</summary>
    public void RefreshAges()
    {
        var now = clock.GetUtcNow();
        foreach (var row in rows)
        {
            row.RefreshAge(now);
        }
    }

    private async Task RefreshAsync()
    {
        driveStatus = LoadingStatus;
        ShowStatus();

        // Querying drive sizes can block on slow or spinning-up media, so it stays off the UI thread.
        var driveQuery = Task.Run(driveService.GetDrives);
        var savedQuery = ListSavedAsync();
        await Task.WhenAll(driveQuery, savedQuery);
        drives = await driveQuery;
        savedScans = await savedQuery;
        RebuildRows();
        driveStatus = string.Format(CultureInfo.CurrentCulture, ReadyStatusFormat, drives.Count);
        ShowStatus();
    }

    // Reads one header per saved scan and deletes folder snapshots, so it stays off the UI thread too.
    private async Task<IReadOnlyList<ScanHistorySavedScan>> ListSavedAsync()
    {
        // A clear asked for earlier must finish first, or the listing could name snapshots it is deleting.
        var clear = savedClear;
        await clear;
        IReadOnlyList<ScanHistorySavedScan> listed;
        try
        {
            listed = await Task.Run(ListSavedDrives);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError(SavedNotListedTitle, exception.Message);
            return Array.Empty<ScanHistorySavedScan>();
        }

        // A clear asked for while this listing ran may have deleted what it found.
        return clear == savedClear ? listed : Array.Empty<ScanHistorySavedScan>();
    }

    // Folder scans are no longer saved, so a snapshot an earlier version left for a folder is deleted when found.
    private IReadOnlyList<ScanHistorySavedScan> ListSavedDrives()
    {
        var savedDrives = new List<ScanHistorySavedScan>();
        foreach (var saved in history.ListSaved())
        {
            if (ResultsStore.IsDriveRoot(saved.RootPath))
            {
                savedDrives.Add(saved);
                continue;
            }

            history.Forget(saved.RootPath);
        }

        return savedDrives;
    }

    // The shell's status bar shows home's text, so a running scan or an opening saved scan speaks there instead of the drive count.
    private void ShowStatus()
    {
        StatusText = activeScan?.StatusText ?? FormatOpeningStatus() ?? driveStatus;
    }

    private string? FormatOpeningStatus()
    {
        return openingPath is null ? null : string.Format(CultureInfo.CurrentCulture, OpeningSavedStatusFormat, openingPath);
    }

    private void OnActiveScanPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StatusText))
        {
            return;
        }

        ShowStatus();
    }

    // A location without a row, such as any folder, gets one at the end while it is scanned.
    private IReadOnlyList<StartLocationViewModel> WithActiveScan(IReadOnlyList<StartLocationViewModel> candidates, DateTimeOffset now)
    {
        // Read once, since a refresh finishing off the UI thread can race the scan detaching.
        var scan = activeScan;
        if (scan is null)
        {
            return candidates;
        }

        if (FindRow(candidates, scan.RootPath) is { } row)
        {
            row.AttachScan(scan);
            return candidates;
        }

        var temporary = new StartFolderViewModel(ResultsStore.NormalizeKey(scan.RootPath), now);
        temporary.AttachScan(scan);
        return candidates.Append(temporary).ToList();
    }

    private static StartLocationViewModel? FindRow(IReadOnlyList<StartLocationViewModel> candidates, string path)
    {
        var key = ResultsStore.NormalizeKey(path);
        return candidates.FirstOrDefault(row => string.Equals(ResultsStore.NormalizeKey(row.Root), key, StringComparison.OrdinalIgnoreCase));
    }

    // Only drives have lasting rows, so every folder row is a temporary one.
    private static bool IsTemporary(StartLocationViewModel row)
    {
        return row is StartFolderViewModel;
    }

    // A kept result is at least as new as its snapshot, so it wins over the saved header.
    private IReadOnlyList<KnownScan> CollectScans()
    {
        var scans = store.Entries
            .Select(entry => new KnownScan(entry.Results.Root.FullPath, new StartScanInfo(entry.ScannedAt, entry.Results.ScannedBytes)))
            .ToList();
        var keys = new HashSet<string>(scans.Select(scan => scan.Key), StringComparer.OrdinalIgnoreCase);
        foreach (var saved in savedScans)
        {
            var scan = new KnownScan(saved.RootPath, new StartScanInfo(saved.ScannedAt, saved.ScannedBytes));
            if (keys.Add(scan.Key))
            {
                scans.Add(scan);
            }
        }

        return scans;
    }

    // Neither a running scan nor a saved scan being opened can take a picked folder, so the picker would only lose it.
    private bool CanPickFolder()
    {
        return activeScan is null && openingPath is null;
    }

    private void PickAndOpenFolder()
    {
        // A relay command runs even when disabled, so a busy home must not open the picker.
        if (!CanPickFolder())
        {
            return;
        }

        var folder = dialogs.PickFolder(PickFolderTitle);
        if (folder is null)
        {
            return;
        }

        openPathCommand.Execute(folder);
    }

    private void RestartAsAdmin()
    {
        // On success the app shuts down; a declined UAC prompt keeps this instance and its notice as they are.
        _ = elevation.TryRestartElevated();
    }

    /// <summary>A location with a kept or saved scan, keyed so "C:\Data\" and "c:\data" are one row.</summary>
    private sealed record KnownScan(string Root, StartScanInfo Info)
    {
        public string Key { get; } = ResultsStore.NormalizeKey(Root);
    }
}
