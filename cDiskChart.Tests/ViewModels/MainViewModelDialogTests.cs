using System.Windows.Input;
using cDiskChart.Services;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelDialogTests
{
    private const string FolderPath = @"X:\Data";
    private const string DriveRoot = @"Y:\";
    private const long DriveTotal = 1000;
    private const long DriveFree = 200;
    private const string VersionPrefix = "Version ";

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ResultsStore store = new();
    private readonly ViewModelTestClock clock = new();
    private readonly ViewModelTestTheme theme = new();

    [Fact]
    public async Task OpenSettings_ShowsTheSettingsDialog_AndCloseHidesIt()
    {
        var main = await CreateMainAsync();

        main.OpenSettingsCommand.Execute(null);
        var opened = main.Dialog;
        var wasOpen = main.IsDialogOpen;
        main.CloseDialogCommand.Execute(null);

        Assert.IsType<SettingsViewModel>(opened);
        Assert.True(wasOpen);
        Assert.Null(main.Dialog);
        Assert.False(main.IsDialogOpen);
    }

    [Fact]
    public async Task OpenAbout_ShowsTheAboutDialogWithANonEmptyVersion()
    {
        var main = await CreateMainAsync();

        main.OpenAboutCommand.Execute(null);

        var about = Assert.IsType<AboutViewModel>(main.Dialog);
        Assert.StartsWith(VersionPrefix, about.VersionText);
        Assert.True(about.VersionText.Length > VersionPrefix.Length);
    }

    [Fact]
    public async Task OpenDialog_WhileOneIsOpen_IsDisabledAndKeepsTheFirst()
    {
        var main = await CreateMainAsync();
        main.OpenSettingsCommand.Execute(null);
        var settings = main.Dialog;

        main.OpenAboutCommand.Execute(null);

        Assert.False(main.OpenAboutCommand.CanExecute(null));
        Assert.False(main.OpenSettingsCommand.CanExecute(null));
        Assert.Same(settings, main.Dialog);
    }

    [Fact]
    public async Task Settings_CheckingATheme_AppliesItAtOnce()
    {
        var main = await CreateMainAsync();
        var settings = OpenSettings(main);

        settings.IsDarkTheme = true;

        Assert.Equal(ShellThemeMode.Dark, theme.Mode);
        Assert.True(settings.IsDarkTheme);
        Assert.False(settings.IsSystemTheme);
    }

    [Fact]
    public async Task ClearScanHistory_Confirmed_DisposesEveryKeptResultAndReturnsToStart()
    {
        var main = await CreateMainAsync();
        var drive = await OpenAndScanAsync(main, DriveRoot);
        var folder = await OpenAndScanAsync(main, FolderPath);
        var settings = OpenSettings(main);

        settings.ClearScanHistoryCommand.Execute(null);
        await main.Start.RefreshTask;

        Assert.Equal(1, dialogs.ConfirmCalls);
        Assert.True(drive.IsDisposed);
        Assert.True(folder.IsDisposed);
        Assert.Empty(store.Entries);
        Assert.Same(main.Start, main.CurrentScreen);
        var row = Assert.IsType<StartDriveViewModel>(Assert.Single(main.Start.Rows));
        Assert.False(row.IsScanned);
        Assert.Same(settings, main.Dialog);
    }

    [Fact]
    public async Task ClearScanHistory_Declined_ChangesNothing()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, DriveRoot);
        var settings = OpenSettings(main);
        dialogs.ConfirmResult = false;

        settings.ClearScanHistoryCommand.Execute(null);

        Assert.Equal(1, dialogs.ConfirmCalls);
        Assert.False(results.IsDisposed);
        Assert.Same(results, store.Find(DriveRoot)!.Results);
        Assert.Same(results, main.CurrentScreen);
    }

    [Fact]
    public async Task ClearScanHistory_WhileScanning_IsDisabledAndAsksNothing()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        var settings = OpenSettings(main);

        var canClearWhileScanning = settings.ClearScanHistoryCommand.CanExecute(null);
        settings.ClearScanHistoryCommand.Execute(null);
        main.CancelScanCommand.Execute(null);
        await main.ScanTask;

        Assert.False(canClearWhileScanning);
        Assert.Equal(0, dialogs.ConfirmCalls);
        Assert.True(settings.ClearScanHistoryCommand.CanExecute(null));
    }

    [Fact]
    public async Task Escape_WithADialogOverAScan_ClosesTheDialogBeforeCancelling()
    {
        var main = await CreateMainAsync();
        main.OpenPathCommand.Execute(FolderPath);
        main.OpenSettingsCommand.Execute(null);

        main.EscapeCommand.Execute(null);
        var scanningAfterFirstEscape = main.IsScanning;
        main.EscapeCommand.Execute(null);
        await main.ScanTask;

        Assert.Null(main.Dialog);
        Assert.True(scanningAfterFirstEscape);
        Assert.False(main.IsScanning);
    }

    [Fact]
    public async Task Escape_WithADialogOverResults_KeepsTheFilters()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, FolderPath);
        results.ToggleCategoryCommand.Execute(results.Legend.First());
        main.OpenAboutCommand.Execute(null);

        main.EscapeCommand.Execute(null);

        Assert.Null(main.Dialog);
        Assert.True(results.IsFiltered);
    }

    [Fact]
    public async Task Shortcuts_WhileADialogIsOpen_DoNotActOnTheScreenBehind()
    {
        var main = await CreateMainAsync();
        var results = await OpenAndScanAsync(main, FolderPath);
        results.NavigateToCommand.Execute(results.Root.Children.Single(child => child.Name == "Docs"));
        var shortcuts = Shortcuts(main);
        var enabledBefore = shortcuts.Where(command => command.CanExecute(null)).ToList();

        main.OpenSettingsCommand.Execute(null);
        var enabledWithDialog = shortcuts.Where(command => command.CanExecute(null)).ToList();
        main.CloseDialogCommand.Execute(null);

        Assert.Contains(main.NavigateUpCommand, enabledBefore);
        Assert.Contains(main.NavigateBackCommand, enabledBefore);
        Assert.Contains(main.RescanCommand, enabledBefore);
        Assert.Contains(main.FocusSearchCommand, enabledBefore);
        Assert.Contains(main.ExportCsvCommand, enabledBefore);
        Assert.Empty(enabledWithDialog);
        Assert.Equal(enabledBefore, shortcuts.Where(command => command.CanExecute(null)));
    }

    /// <summary>Every command MainWindow binds a key to, plus the command row's Home.</summary>
    private static ICommand[] Shortcuts(MainViewModel main)
    {
        return new[]
        {
            main.NavigateUpCommand,
            main.NavigateBackCommand,
            main.NavigateForwardCommand,
            main.AddSelectionToCollectorCommand,
            main.DeleteSelectionCommand,
            main.RescanCommand,
            main.FocusSearchCommand,
            main.ExportCsvCommand,
            main.GoHomeCommand,
        };
    }

    private static SettingsViewModel OpenSettings(MainViewModel main)
    {
        main.OpenSettingsCommand.Execute(null);
        return Assert.IsType<SettingsViewModel>(main.Dialog);
    }

    private async Task<MainViewModel> CreateMainAsync()
    {
        var drives = new ViewModelTestFixedDrives(new[] { new DriveEntry(DriveRoot, "Data", DriveTotal, DriveFree, "Fixed") });
        var main = ViewModelTestMain.Create(scanner, dialogs, drives, store, clock, theme);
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
}
