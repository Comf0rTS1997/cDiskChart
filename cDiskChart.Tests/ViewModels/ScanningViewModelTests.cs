using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ScanningViewModelTests : IDisposable
{
    private const string AnyPath = @"X:\data";
    private const long DriveBytes = 100;
    private const long HalfwayBytes = 42;
    private const double HalfwayFraction = 0.42;
    private static readonly TimeSpan withinRefresh = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan pastRefresh = TimeSpan.FromMilliseconds(200);
    private const long PreviewRootFileBytes = 100;
    private const long PreviewDriveTotal = 2000;
    private const long PreviewDriveFree = 500;
    private static readonly TimeSpan pastSignalTime = TimeSpan.FromSeconds(3);

    private readonly ScanPauseGate pause = new();

    public void Dispose()
    {
        pause.Dispose();
    }

    [Fact]
    public void Report_RefreshesTheTextsAtMostFourTimesASecond()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock);

        scanning.Report(Files(10));
        clock.Advance(withinRefresh);
        scanning.Report(Files(20));
        var throttled = scanning.FilesText;
        clock.Advance(pastRefresh);
        scanning.Report(Files(30));

        Assert.Equal(Count(10), throttled);
        Assert.Equal(Count(30), scanning.FilesText);
    }

    [Fact]
    public void Report_LeavesTextsWhoseFormattedValueDidNotChangeUntouched()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock);
        scanning.Report(Files(10));
        var changed = new List<string?>();
        scanning.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        clock.Advance(withinRefresh + pastRefresh);
        scanning.Report(Files(20));

        Assert.Contains(nameof(ScanningViewModel.FilesText), changed);
        Assert.DoesNotContain(nameof(ScanningViewModel.ElapsedText), changed);
        Assert.DoesNotContain(nameof(ScanningViewModel.EtaText), changed);
        Assert.DoesNotContain(nameof(ScanningViewModel.CurrentPath), changed);
    }

    [Fact]
    public void MarkComparing_NamesTheComparisonStep_AndCancelingReplacesIt()
    {
        var scanning = Create(new ViewModelTestClock());
        var beforeComparing = scanning.PhaseText;

        scanning.MarkComparing();
        var comparing = scanning.PhaseText;
        scanning.MarkCanceling();

        Assert.Equal(string.Empty, beforeComparing);
        Assert.Equal(ScanningViewModel.ComparingPhase, comparing);
        Assert.Equal(ScanningViewModel.StoppingPhase, scanning.PhaseText);
    }

    [Fact]
    public void MarkComparing_AfterCanceling_KeepsTheStoppingPhase()
    {
        var scanning = Create(new ViewModelTestClock());
        scanning.MarkCanceling();

        scanning.MarkComparing();

        Assert.Equal(ScanningViewModel.StoppingPhase, scanning.PhaseText);
    }

    [Fact]
    public void PauseCommand_PausesTheGateAndNamesThePause_AndASecondRunResumes()
    {
        var scanning = Create(new ViewModelTestClock());

        scanning.PauseCommand.Execute(null);
        var gatePaused = pause.IsPaused;
        var screenPaused = scanning.IsPaused;
        var pausedPhase = scanning.PhaseText;
        var pausedStatus = scanning.StatusText;
        scanning.PauseCommand.Execute(null);

        Assert.True(gatePaused);
        Assert.True(screenPaused);
        Assert.Equal(ScanningViewModel.PausedPhase, pausedPhase);
        Assert.StartsWith(ScanningViewModel.PausedPhase, pausedStatus);
        Assert.False(pause.IsPaused);
        Assert.False(scanning.IsPaused);
        Assert.Equal(string.Empty, scanning.PhaseText);
        Assert.Equal(Create(new ViewModelTestClock()).StatusText, scanning.StatusText);
    }

    [Fact]
    public void ElapsedAndDuration_LeavePausedTimeOut()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock);
        clock.Advance(TimeSpan.FromSeconds(10));
        scanning.PauseCommand.Execute(null);
        clock.Advance(TimeSpan.FromMinutes(5));
        scanning.PauseCommand.Execute(null);
        clock.Advance(TimeSpan.FromSeconds(5));

        scanning.Report(Files(10));
        var duration = scanning.Stop();

        Assert.Equal(ScanningFormat.FormatElapsed(TimeSpan.FromSeconds(15)), scanning.ElapsedText);
        Assert.Equal(TimeSpan.FromSeconds(15), duration);
    }

    [Fact]
    public void Stop_WhilePaused_LeavesTheCurrentPauseOut()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock);
        clock.Advance(TimeSpan.FromSeconds(20));
        scanning.PauseCommand.Execute(null);
        clock.Advance(TimeSpan.FromMinutes(1));

        var duration = scanning.Stop();

        Assert.Equal(TimeSpan.FromSeconds(20), duration);
    }

    [Fact]
    public void CanPause_TurnsFalseOnceStopped_AndPauseThenLeavesTheDisposedGateAlone()
    {
        var scanning = Create(new ViewModelTestClock());
        var canPauseWhileWalking = scanning.CanPause;

        scanning.Stop();
        pause.Dispose();
        scanning.PauseCommand.Execute(null);

        Assert.True(canPauseWhileWalking);
        Assert.False(scanning.CanPause);
        Assert.False(scanning.PauseCommand.CanExecute(null));
        Assert.False(scanning.IsPaused);
    }

    [Fact]
    public void CanPause_TurnsFalseWhileCancelingOrComparing()
    {
        var canceling = Create(new ViewModelTestClock());
        var comparing = Create(new ViewModelTestClock());

        canceling.MarkCanceling();
        comparing.MarkComparing();

        Assert.False(canceling.CanPause);
        Assert.False(canceling.PauseCommand.CanExecute(null));
        Assert.False(comparing.CanPause);
        Assert.False(comparing.PauseCommand.CanExecute(null));
    }

    [Fact]
    public void SummaryText_FollowsTheEstimateThePauseAndTheStepsAfterTheWalk()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock, ScanningEstimateBasis.ForDrive(DriveBytes));
        var beforeEstimate = scanning.SummaryText;
        scanning.Report(Files(0));
        clock.Advance(pastSignalTime);

        scanning.Report(Files(HalfwayBytes));
        var running = scanning.SummaryText;
        scanning.PauseCommand.Execute(null);
        var paused = scanning.SummaryText;
        scanning.PauseCommand.Execute(null);
        var resumed = scanning.SummaryText;
        scanning.Stop();
        scanning.MarkComparing();
        var comparing = scanning.SummaryText;
        scanning.MarkCanceling();

        var percent = ScanningFormat.FormatPercent(HalfwayFraction);
        Assert.Equal(ScanningFormat.EstimatingText, beforeEstimate);
        Assert.Equal(ScanningFormat.FormatSummary(percent, ScanningFormat.UnderAMinuteText), running);
        Assert.Equal(ScanningFormat.FormatSummary(ScanningViewModel.PausedPhase, percent), paused);
        Assert.Equal(running, resumed);
        Assert.Equal(ScanningViewModel.ComparingPhase, comparing);
        Assert.Equal(ScanningViewModel.StoppingPhase, scanning.SummaryText);
    }

    [Fact]
    public void EtaText_IsEmptyWhilePaused_EvenAfterARefresh_AndComesBackOnResume()
    {
        var clock = new ViewModelTestClock();
        var scanning = Create(clock, ScanningEstimateBasis.ForDrive(DriveBytes));
        scanning.Report(Files(0));
        clock.Advance(pastSignalTime);
        scanning.Report(Files(HalfwayBytes));
        var running = scanning.EtaText;
        clock.Advance(TimeSpan.FromSeconds(1));

        scanning.PauseCommand.Execute(null);
        var pausedAtOnce = scanning.EtaText;
        scanning.Report(Files(HalfwayBytes));
        var pausedAfterRefresh = scanning.EtaText;
        var pausedSummary = scanning.SummaryText;
        scanning.PauseCommand.Execute(null);

        Assert.Equal(ScanningFormat.UnderAMinuteText, running);
        Assert.Equal(string.Empty, pausedAtOnce);
        Assert.Equal(string.Empty, pausedAfterRefresh);
        Assert.Equal(ScanningFormat.FormatSummary(ScanningViewModel.PausedPhase, ScanningFormat.FormatPercent(HalfwayFraction)), pausedSummary);
        Assert.Equal(running, scanning.EtaText);
    }

    [Fact]
    public void Preview_IsEmptyBeforeTheFirstSnapshot_AndAReportWithoutOneKeepsTheLast()
    {
        var scanning = Create(new ViewModelTestClock());
        var beforeSnapshot = scanning.PreviewRoot;
        var itemsBeforeSnapshot = scanning.PreviewItems;
        var snapshot = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 300, 600);

        scanning.Report(Files(1) with { Preview = snapshot });
        var items = scanning.PreviewItems;
        scanning.Report(Files(2));

        Assert.Null(beforeSnapshot);
        Assert.Empty(itemsBeforeSnapshot);
        Assert.Same(snapshot, scanning.PreviewRoot);
        Assert.Same(items, scanning.PreviewItems);
        Assert.Equal(new[] { ScanningPreviewTestSnapshot.FolderName(1), ScanningPreviewTestSnapshot.FolderName(0) }, items.Select(item => item.Name));
        Assert.DoesNotContain(snapshot.Children, child => child.IsSynthetic);
    }

    [Fact]
    public void Preview_IsReplacedWholesale_AndStopsUpdatingOnceStopped()
    {
        var scanning = Create(new ViewModelTestClock());
        var first = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 300);
        var second = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 300, 600);
        var changed = new List<string?>();
        scanning.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        scanning.Report(Files(1) with { Preview = first });
        scanning.Report(Files(2) with { Preview = second });
        var shownBeforeStop = scanning.PreviewRoot;
        scanning.Stop();
        scanning.Report(Files(3) with { Preview = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 900) });

        Assert.Same(second, shownBeforeStop);
        Assert.Same(second, scanning.PreviewRoot);
        Assert.Equal(2, scanning.PreviewItems.Count);
        Assert.Equal(2, changed.Count(name => name == nameof(ScanningViewModel.PreviewRoot)));
    }

    [Fact]
    public void Preview_OfADriveScan_AddsFreeSpaceAndTheUsedSpaceNotScannedYet()
    {
        var scanning = Create(new ViewModelTestClock(), ScanningEstimateBasis.ForDrive(PreviewDriveTotal, PreviewDriveFree));
        var early = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 300);
        var later = ScanningPreviewTestSnapshot.Create(PreviewRootFileBytes, 300, 400);

        scanning.Report(Files(1) with { Preview = early });
        var earlyHidden = Synthetic(early, FileCategory.Hidden);
        var earlyItems = scanning.PreviewItems;
        scanning.Report(Files(2) with { Preview = later });

        Assert.Equal(PreviewDriveTotal - PreviewDriveFree - 400, earlyHidden);
        Assert.Equal(PreviewDriveTotal - PreviewDriveFree - 800, Synthetic(later, FileCategory.Hidden));
        Assert.Equal(PreviewDriveFree, Synthetic(later, FileCategory.FreeSpace));
        Assert.Equal(PreviewDriveTotal, later.Size);
        Assert.Equal(0.75, Assert.Single(earlyItems).Fraction);
        Assert.Equal(new[] { 0.5, 0.375 }, scanning.PreviewItems.Select(item => item.Fraction));
    }

    private static long Synthetic(FileNode snapshot, FileCategory category)
    {
        return Assert.Single(snapshot.Children, child => child.IsSynthetic && child.Category == category).Size;
    }

    private ScanningViewModel Create(ViewModelTestClock clock)
    {
        return Create(clock, ScanningEstimateBasis.ForFolder());
    }

    private ScanningViewModel Create(ViewModelTestClock clock, ScanningEstimateBasis basis)
    {
        return new ScanningViewModel(AnyPath, new ScanningEstimator(basis), clock, pause, new MvvmRelayCommand(() => { }));
    }

    private static ScanProgress Files(long files)
    {
        return new ScanProgress(files, files, AnyPath, 1, 1);
    }

    private static string Count(long files)
    {
        return files.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
    }
}
