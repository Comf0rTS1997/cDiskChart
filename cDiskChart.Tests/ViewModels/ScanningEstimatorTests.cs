using cDiskChart.Scanning;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ScanningEstimatorTests
{
    private const long DriveUsedBytes = 100_000;
    private const long BytesPerPercent = DriveUsedBytes / 100;
    private const string AnyPath = @"X:\data";
    private const double Tolerance = 0.5;
    private const int StalledSeconds = 300;

    [Fact]
    public void DriveScan_ShowsEstimatingUntilTwoSecondsAndOnePercent()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));

        var tooEarly = estimator.Update(Bytes(5 * BytesPerPercent), TimeSpan.FromSeconds(1));
        var enoughTime = estimator.Update(Bytes(6 * BytesPerPercent), TimeSpan.FromSeconds(2));

        Assert.False(tooEarly.HasEstimate);
        Assert.Equal(ScanningFormat.EstimatingText, ScanningFormat.FormatEta(tooEarly));
        Assert.True(enoughTime.HasEstimate);
    }

    [Fact]
    public void SteadyProgress_ExtrapolatesTheRemainingTime()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));
        ScanningEstimate estimate = null!;

        for (var second = 0; second <= 10; second++)
        {
            estimate = estimator.Update(Bytes(second * BytesPerPercent), TimeSpan.FromSeconds(second));
        }

        Assert.NotNull(estimate.Remaining);
        Assert.InRange(estimate.Remaining!.Value.TotalSeconds, 90 - Tolerance, 90 + Tolerance);
        Assert.Equal("About 2 min left", ScanningFormat.FormatEta(estimate));
    }

    [Fact]
    public void SuddenBurst_MovesTheEstimateLessThanTheRawRate()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));
        for (var second = 0; second <= 10; second++)
        {
            estimator.Update(Bytes(second * BytesPerPercent), TimeSpan.FromSeconds(second));
        }

        // One second that covers 20% would leave 70% at 20%/s, i.e. 3.5 s, without smoothing.
        var afterBurst = estimator.Update(Bytes(30 * BytesPerPercent), TimeSpan.FromSeconds(11));

        Assert.True(afterBurst.Remaining!.Value.TotalSeconds > 10);
    }

    [Fact]
    public void Fraction_NeverGoesBackwards()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForFolder());

        var first = estimator.Update(Directories(100, 200), TimeSpan.FromSeconds(1));
        var afterManyNewFolders = estimator.Update(Directories(110, 800), TimeSpan.FromSeconds(2));

        Assert.Equal(0.5, first.Fraction);
        Assert.Equal(0.5, afterManyNewFolders.Fraction);
    }

    [Fact]
    public void FolderScan_DoesNotLatchAnEarlyRatioBeforeEnoughDirectories()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForFolder());

        var early = estimator.Update(Directories(1, 2), TimeSpan.FromMilliseconds(500));
        var trusted = estimator.Update(Directories(64, 1000), TimeSpan.FromSeconds(3));

        Assert.Equal(0, early.Fraction);
        Assert.Equal(0.064, trusted.Fraction, 3);
    }

    [Fact]
    public void PastTheEstimate_ShowsFinishingUpAndNeverAFullPercentage()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));
        estimator.Update(Bytes(0), TimeSpan.Zero);

        var past = estimator.Update(Bytes(DriveUsedBytes * 2), TimeSpan.FromSeconds(5));

        Assert.True(past.IsFinishingUp);
        Assert.Null(past.Remaining);
        Assert.Equal(ScanningEstimator.MaxFraction, past.Fraction);
        Assert.Equal(ScanningFormat.FinishingUpText, ScanningFormat.FormatEta(past));
        Assert.NotEqual(1.0.ToString("P0"), ScanningFormat.FormatPercent(past.Fraction));
    }

    [Fact]
    public void NearTheEnd_NeverReportsAZeroOrNegativeTime()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));
        estimator.Update(Bytes(0), TimeSpan.Zero);
        estimator.Update(Bytes(50 * BytesPerPercent), TimeSpan.FromSeconds(5));

        var almostDone = estimator.Update(Bytes(98 * BytesPerPercent), TimeSpan.FromSeconds(10));

        Assert.True(almostDone.IsFinishingUp || almostDone.Remaining > TimeSpan.Zero);
    }

    [Fact]
    public void LongStall_ShowsEstimatingInsteadOfOverflowing()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForFolder());
        estimator.Update(Directories(100, 1000), TimeSpan.Zero);
        estimator.Update(Directories(200, 1000), TimeSpan.FromSeconds(1));
        ScanningEstimate estimate = null!;

        // New folders keep the latched fraction still, so the smoothed rate decays toward zero.
        for (var second = 2; second <= StalledSeconds; second++)
        {
            estimate = estimator.Update(Directories(200 + second, 1000 + (100 * second)), TimeSpan.FromSeconds(second));
        }

        Assert.True(estimate.HasEstimate);
        Assert.Null(estimate.Remaining);
        Assert.Equal(ScanningFormat.EstimatingText, ScanningFormat.FormatEta(estimate));
    }

    [Fact]
    public void FolderScan_WaitsForEnoughDirectoriesAndIsApproximate()
    {
        var basis = ScanningEstimateBasis.ForFolder();
        var estimator = new ScanningEstimator(basis);

        var fewDirectories = estimator.Update(Directories(10, 20), TimeSpan.FromSeconds(5));
        var manyDirectories = estimator.Update(Directories(100, 200), TimeSpan.FromSeconds(6));

        Assert.True(basis.IsApproximate);
        Assert.False(fewDirectories.HasEstimate);
        Assert.True(manyDirectories.HasEstimate);
    }

    [Fact]
    public void Rescan_WeighsBytesAndFilesEqually()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForRescan(1000, 100));

        var estimate = estimator.Update(new ScanProgress(50, 1000, AnyPath, 1, 1), TimeSpan.FromSeconds(1));

        Assert.Equal(0.75, estimate.Fraction);
    }

    [Fact]
    public void BasisWithoutTotals_FallsBackToTheDirectoryQueue()
    {
        Assert.Equal(ScanningEstimateKind.DirectoryQueue, ScanningEstimateBasis.ForDrive(0).Kind);
        Assert.Equal(ScanningEstimateKind.DirectoryQueue, ScanningEstimateBasis.ForRescan(0, 0).Kind);
    }

    [Fact]
    public void DriveBasis_WithTotals_KeepsThemForThePreview_AndMeasuresUsedSpace()
    {
        const long Total = 1000;
        const long Free = 200;

        var withTotals = ScanningEstimateBasis.ForDrive(Total, Free);
        var emptyDrive = ScanningEstimateBasis.ForDrive(Total, Total);

        Assert.Equal(ScanningEstimateBasis.ForDrive(Total - Free) with { DriveTotalBytes = Total, DriveFreeBytes = Free }, withTotals);
        Assert.True(withTotals.HasDriveSpace);
        Assert.Equal(Total - Free, withTotals.ExpectedBytes);
        Assert.Equal(ScanningEstimateKind.DirectoryQueue, emptyDrive.Kind);
        Assert.True(emptyDrive.HasDriveSpace);
        Assert.False(ScanningEstimateBasis.ForDrive(Total - Free).HasDriveSpace);
        Assert.False(ScanningEstimateBasis.ForFolder().HasDriveSpace);
    }

    [Fact]
    public void Rates_AreSmoothedPerSecond()
    {
        var estimator = new ScanningEstimator(ScanningEstimateBasis.ForDrive(DriveUsedBytes));
        estimator.Update(new ScanProgress(0, 0, AnyPath, 1, 1), TimeSpan.Zero);

        var estimate = estimator.Update(new ScanProgress(500, 2000, AnyPath, 1, 1), TimeSpan.FromSeconds(2));

        Assert.Equal(250, estimate.FilesPerSecond);
        Assert.Equal(1000, estimate.BytesPerSecond);
    }

    private static ScanProgress Bytes(long bytes)
    {
        return new ScanProgress(bytes / BytesPerPercent, bytes, AnyPath, 1, 1);
    }

    private static ScanProgress Directories(long done, long found)
    {
        return new ScanProgress(done, done, AnyPath, done, found);
    }
}
