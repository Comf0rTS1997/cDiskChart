using System.IO;
using System.Windows;
using System.Windows.Threading;
using cDiskChart.History;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart;

/// <summary>The single place that picks concrete services, so everything else depends on interfaces.</summary>
public partial class App : Application
{
    private const string UnexpectedErrorTitle = "Unexpected error";
    private const string AppDataFolderName = "cDiskChart";
    private const string HistoryFolderName = "History";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var theme = new ThemeService(this);
        var dialogs = new DialogService();
        var mainViewModel = new MainViewModel(
            new DriveService(),
            new DiskScanner(),
            new FileActionService(TimeProvider.System),
            new CsvExportService(),
            dialogs,
            theme,
            new ElevationService(this),
            new ResultsStore(),
            new ScanHistoryStore(GetHistoryDirectory()),
            TimeProvider.System);
        var window = new MainWindow(mainViewModel);
        MainWindow = window;
        window.Show();
    }

    // Local, not roaming: snapshots describe this machine's disks and can be large.
    private static string GetHistoryDirectory()
    {
        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localData, AppDataFolderName, HistoryFolderName);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Surface the failure to the user instead of terminating; the operation that threw is abandoned.
        MessageBox.Show(MainWindow, e.Exception.Message, UnexpectedErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
