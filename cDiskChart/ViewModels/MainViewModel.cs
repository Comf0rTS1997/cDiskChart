using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Input;
using cDiskChart.History;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>Holds shell-wide state so window shortcuts work whichever screen is shown.</summary>
public sealed partial class MainViewModel : MvvmObservableObject, IShellDialogHost
{
    private const string ExportTitle = "Export CSV";
    private const string ExportFailedTitle = "Export failed";
    private const string CsvFilter = "CSV files (*.csv)|*.csv";
    private const string ExportedMessageFormat = "Exported {0} to {1}";
    private const string ClearHistoryTitle = "Clear scan history";
    private const string ClearHistoryMessage = "Forget every scan cDiskChart remembers? Open results close, and the next scan cannot show what grew since then.";

    private readonly IDriveService driveService;
    private readonly IDiskScanner scanner;
    private readonly ICsvExportService csvExport;
    private readonly IDialogService dialogs;
    private readonly IThemeService theme;
    private readonly IResultsStore store;
    private readonly IScanHistoryStore history;
    private readonly TimeProvider clock;
    private readonly MvvmAsyncCommand openPathCommand;
    private readonly MvvmAsyncCommand rescanPathCommand;
    private readonly MvvmRelayCommand clearScanHistoryCommand;
    private readonly ResultsServices resultsServices;
    private ScreenViewModel currentScreen;
    private ResultsStoreEntry? shownEntry;
    private ShellDialogViewModel? dialog;
    private Task historyClear = Task.CompletedTask;

    public MainViewModel(
        IDriveService driveService,
        IDiskScanner scanner,
        IFileActionService fileActions,
        ICsvExportService csvExport,
        IDialogService dialogs,
        IThemeService theme,
        IElevationService elevation,
        IResultsStore store,
        IScanHistoryStore history,
        TimeProvider clock)
    {
        this.driveService = driveService;
        this.scanner = scanner;
        this.csvExport = csvExport;
        this.dialogs = dialogs;
        this.theme = theme;
        this.store = store;
        this.history = history;
        this.clock = clock;

        openPathCommand = new MvvmAsyncCommand(parameter => OpenAsync((string)parameter!), CanOpenPath);
        rescanPathCommand = new MvvmAsyncCommand(parameter => ScanAsync((string)parameter!), CanOpenPath);
        resultsServices = new ResultsServices(fileActions, dialogs, this, driveService, clock, openPathCommand);
        CancelScanCommand = new MvvmRelayCommand(CancelScan, () => IsScanning);
        ShowScanDetailsCommand = new MvvmRelayCommand(ShowScanDetails, () => !IsDialogOpen && activeScan is not null);
        hideScanDetailsCommand = new MvvmRelayCommand(HideScanDetails, () => !IsDialogOpen && currentScreen is ScanningViewModel);
        RescanCommand = new MvvmRelayCommand(Rescan, () => !IsDialogOpen && Results is { IsBusy: false } && !IsScanning);
        ExportCsvCommand = new MvvmAsyncCommand(ExportCsvAsync, () => !IsDialogOpen && Results is { IsBusy: false });
        GoHomeCommand = new MvvmRelayCommand(GoHome, () => !IsDialogOpen && Results is { IsBusy: false });
        EscapeCommand = new MvvmRelayCommand(Escape);
        clearScanHistoryCommand = new MvvmRelayCommand(ConfirmClearScanHistory, CanClearScanHistory);
        OpenSettingsCommand = CreateDialogCommand(() => new SettingsViewModel(theme, clearScanHistoryCommand));
        OpenAboutCommand = CreateDialogCommand(() => new AboutViewModel(FindProductAssembly()));
        CloseDialogCommand = new MvvmRelayCommand(CloseDialog, () => IsDialogOpen);
        NavigateUpCommand = CreateResultsCommand(results => results.NavigateUpCommand);
        NavigateBackCommand = new MvvmRelayCommand(NavigateBack, CanNavigateBack);
        NavigateForwardCommand = CreateResultsCommand(results => results.ForwardCommand);
        AddSelectionToCollectorCommand = CreateResultsCommand(results => results.AddSelectedToCollectorCommand);
        DeleteSelectionCommand = CreateResultsCommand(results => results.DeleteSelectedCommand);
        FocusSearchCommand = new MvvmRelayCommand(() => Results?.RequestSearchFocus(), () => !IsDialogOpen && Results is not null);
        ShowUsageCommand = new MvvmRelayCommand(ShowUsage, CanSwitchView);
        ShowGrowthCommand = new MvvmRelayCommand(ShowGrowth, () => CanSwitchView() && IsGrowthAvailable);

        Start = new StartViewModel(driveService, dialogs, elevation, store, history, clock, OpenPathCommand, RescanPathCommand, ShowScanDetailsCommand);
        currentScreen = Start;
        Start.RefreshCommand.Execute(null);
    }

    public StartViewModel Start { get; }

    public ScreenViewModel CurrentScreen
    {
        get => currentScreen;
        private set
        {
            if (SetProperty(ref currentScreen, value, nameof(CurrentScreen)))
            {
                OnPropertyChanged(nameof(Results));
                OnPropertyChanged(nameof(IsResultsVisible));
                OnPropertyChanged(nameof(IsScanDetailsShown));
                NotifyViewSwitchChanged();

                // Screens also change without input, when a scan ends or fails, so screen-bound buttons ask again now.
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Null unless results are shown, so shortcuts never act on a hidden screen.</summary>
    public ResultsViewModel? Results => currentScreen as ResultsViewModel;

    public bool IsResultsVisible => Results is not null;

    public bool IsScanning => scanCancellation is not null;

    /// <summary>The one dialog shown over the screen, or null; while set, the screen behind ignores input.</summary>
    public ShellDialogViewModel? Dialog
    {
        get => dialog;
        private set
        {
            if (SetProperty(ref dialog, value, nameof(Dialog)))
            {
                OnPropertyChanged(nameof(IsDialogOpen));

                // Command row buttons and window shortcuts ask again now, so none of them acts behind the dialog.
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsDialogOpen => dialog is not null;

    /// <summary>Reopens a kept result, else rebuilds a saved one, and scans only when there is neither.</summary>
    public ICommand OpenPathCommand => openPathCommand;

    /// <summary>Always scans; the kept result is replaced only when the new scan succeeds.</summary>
    public ICommand RescanPathCommand => rescanPathCommand;

    /// <summary>The latest open or scan; tests await it instead of polling.</summary>
    internal Task ScanTask => Task.WhenAll(openPathCommand.LastRun, rescanPathCommand.LastRun);

    /// <summary>The latest deletion of saved snapshots; tests await it instead of polling.</summary>
    internal Task HistoryClearTask => historyClear;

    public ICommand CancelScanCommand { get; }

    public ICommand RescanCommand { get; }

    public ICommand ExportCsvCommand { get; }

    public ICommand GoHomeCommand { get; }

    /// <summary>Closes an open dialog, then leaves the scan's detail screen, before it cancels a scan or clears filters.</summary>
    public ICommand EscapeCommand { get; }

    public ICommand OpenSettingsCommand { get; }

    public ICommand OpenAboutCommand { get; }

    public ICommand CloseDialogCommand { get; }

    public ICommand NavigateUpCommand { get; }

    public ICommand NavigateBackCommand { get; }

    public ICommand NavigateForwardCommand { get; }

    public ICommand AddSelectionToCollectorCommand { get; }

    public ICommand DeleteSelectionCommand { get; }

    public ICommand FocusSearchCommand { get; }

    // Opening or scanning leaves the shown result, so it waits while a delete or export still uses that result.
    private bool CanOpenPath(object? parameter)
    {
        return parameter is string { Length: > 0 } && !IsScanning && !isOpeningSaved && Results is not { IsBusy: true };
    }

    private Task OpenAsync(string path)
    {
        if (store.Find(path) is not { } kept)
        {
            return OpenSavedOrScanAsync(path);
        }

        // The kept view models still hold folder, history, collector and filters, so showing them restores all of them.
        store.MarkOpened(kept.Results);
        ShowResults(kept);
        return Task.CompletedTask;
    }

    private void Rescan()
    {
        if (Results is null)
        {
            return;
        }

        RescanPathCommand.Execute(Results.Root.FullPath);
    }

    private async Task ExportCsvAsync()
    {
        var results = Results;
        if (results is null)
        {
            return;
        }

        var target = dialogs.PickSaveFile(ExportTitle, CsvFilter, results.SuggestedExportFileName);
        if (target is null)
        {
            return;
        }

        string? written;
        try
        {
            written = await results.ExportAsync(csvExport, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError(ExportFailedTitle, exception.Message);
            return;
        }

        if (written is null)
        {
            return;
        }

        dialogs.ShowInfo(ExportTitle, string.Format(CultureInfo.CurrentCulture, ExportedMessageFormat, written, target));
    }

    private void GoHome()
    {
        // A relay command runs even when disabled, so a delete or export in flight must not lose its result here.
        if (Results is not { IsBusy: false })
        {
            return;
        }

        // A drive's result stays in the store, so its home row offers Open and Rescan; a folder's is disposed.
        ShowStart();
    }

    private void ShowStart()
    {
        Show(null, Start);
        Start.RebuildRows();
        Start.RefreshCommand.Execute(null);
    }

    /// <summary>The one place the shown entry changes, so a result the store does not keep is disposed once it is off screen.</summary>
    private void Show(ResultsStoreEntry? entry, ScreenViewModel screen)
    {
        var left = shownEntry;
        shownEntry = entry;
        CurrentScreen = screen;
        if (left is null || left == entry || store.Find(left.Results.Root.FullPath) == left)
        {
            return;
        }

        left.Results.Dispose();
        left.Growth?.Dispose();
    }

    private bool CanClearScanHistory()
    {
        // A scan, a saved scan being opened or a delete in flight still uses its result, so none may have it disposed underneath.
        return !IsScanning && !isOpeningSaved && Results is not { IsBusy: true };
    }

    private void ConfirmClearScanHistory()
    {
        if (!CanClearScanHistory() || !dialogs.Confirm(ClearHistoryTitle, ClearHistoryMessage))
        {
            return;
        }

        ClearScanHistory();
    }

    /// <summary>The one place that forgets earlier scans, so every kind of scan history is cleared together.</summary>
    private void ClearScanHistory()
    {
        // A shown result is left first, so no view outlives the tree the store disposes, and an unkept one is disposed once.
        Show(null, Start);
        store.Clear();
        historyClear = ClearSavedScansAsync(historyClear);
        historyClear.FireAndSurface();

        // Home forgets its saved rows before it rebuilds, and its next listing waits for the deletion.
        Start.ForgetSavedScans(historyClear);
        ShowStart();
    }

    private MvvmRelayCommand CreateDialogCommand(Func<ShellDialogViewModel> create)
    {
        return new MvvmRelayCommand(() => OpenDialog(create), () => !IsDialogOpen);
    }

    private void OpenDialog(Func<ShellDialogViewModel> create)
    {
        // One dialog at a time: a second request while one is open is ignored.
        if (IsDialogOpen)
        {
            return;
        }

        Dialog = create();
    }

    bool IShellDialogHost.TryShow(ShellDialogViewModel shown)
    {
        if (IsDialogOpen)
        {
            return false;
        }

        Dialog = shown;
        return true;
    }

    void IShellDialogHost.Close(ShellDialogViewModel shown)
    {
        if (dialog != shown)
        {
            return;
        }

        Dialog = null;
    }

    // A dialog with work in flight cancels that work instead, and whoever showed it closes it once the work ends.
    private void CloseDialog()
    {
        if (dialog is null || !dialog.RequestClose())
        {
            return;
        }

        Dialog = null;
    }

    // The entry assembly is null only under a native host, where this assembly is the product itself.
    private static Assembly FindProductAssembly()
    {
        return Assembly.GetEntryAssembly() ?? typeof(MainViewModel).Assembly;
    }

    private void Escape()
    {
        if (IsDialogOpen)
        {
            CloseDialog();
            return;
        }

        // The detail screen is only a view of the scan, so Esc leaves it and the scan keeps running.
        if (currentScreen is ScanningViewModel)
        {
            HideScanDetails();
            return;
        }

        if (IsScanning)
        {
            CancelScan();
            return;
        }

        var clear = Results?.ClearFiltersCommand;
        if (clear is not null && clear.CanExecute(null))
        {
            clear.Execute(null);
        }
    }

    private MvvmRelayCommand CreateResultsCommand(Func<ResultsViewModel, ICommand> select)
    {
        return new MvvmRelayCommand(
            () => Execute(Results is null ? null : select(Results)),
            () => !IsDialogOpen && Results is not null && select(Results).CanExecute(null));
    }

    // Alt+Left also leaves the scan's detail screen, the one other screen with a way back.
    private void NavigateBack()
    {
        if (currentScreen is ScanningViewModel)
        {
            HideScanDetails();
            return;
        }

        Execute(Results?.BackCommand);
    }

    private bool CanNavigateBack()
    {
        if (currentScreen is ScanningViewModel)
        {
            return hideScanDetailsCommand.CanExecute(null);
        }

        return !IsDialogOpen && Results is not null && Results.BackCommand.CanExecute(null);
    }

    private static void Execute(ICommand? command)
    {
        if (command is null || !command.CanExecute(null))
        {
            return;
        }

        command.Execute(null);
    }
}
