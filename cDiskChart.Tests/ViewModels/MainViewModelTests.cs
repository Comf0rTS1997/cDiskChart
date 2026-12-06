using cDiskChart.Models;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelTests
{
    private const string ScanPath = @"C:\scan-target";
    private const string IoFailureMessage = "The device is not ready.";

    [Fact]
    public void Scan_UnexpectedException_EndsTheScanThenSurfacesOnUiContext()
    {
        var dialogs = new ViewModelTestDialogs();
        var main = CreateMain(new FailingScanner(new InvalidOperationException()), dialogs);
        var uiContext = new CapturingContext();
        var originalContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try
        {
            main.OpenPathCommand.Execute(ScanPath);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(originalContext);
        }

        Assert.IsType<StartViewModel>(main.CurrentScreen);
        Assert.False(main.IsScanning);
        Assert.Null(main.ActiveScan);
        var posted = Assert.Single(uiContext.Posted);
        Assert.Throws<InvalidOperationException>(() => posted.Callback(posted.State));
    }

    [Fact]
    public void Scan_IoException_ShowsErrorAndStaysHome()
    {
        var dialogs = new ViewModelTestDialogs();
        var main = CreateMain(new FailingScanner(new IOException(IoFailureMessage)), dialogs);

        main.OpenPathCommand.Execute(ScanPath);

        Assert.IsType<StartViewModel>(main.CurrentScreen);
        Assert.False(main.IsScanning);
        Assert.Equal(new[] { IoFailureMessage }, dialogs.Errors);
    }

    private static MainViewModel CreateMain(IDiskScanner scanner, ViewModelTestDialogs dialogs)
    {
        return ViewModelTestMain.Create(scanner, dialogs, new ViewModelTestDrives(), new ResultsStore(), new ViewModelTestClock());
    }

    /// <summary>Keeps posted callbacks so the test sees what would reach the app-level handler.</summary>
    private sealed class CapturingContext : SynchronizationContext
    {
        public List<(SendOrPostCallback Callback, object? State)> Posted { get; } = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            Posted.Add((d, state));
        }
    }

    private sealed class FailingScanner : IDiskScanner
    {
        private readonly Exception failure;

        public FailingScanner(Exception failure)
        {
            this.failure = failure;
        }

        public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
        {
            return Task.FromException<FileNode>(failure);
        }
    }
}
