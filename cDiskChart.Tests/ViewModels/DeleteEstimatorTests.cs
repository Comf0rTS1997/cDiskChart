using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class DeleteEstimatorTests
{
    private const long TotalFiles = 10_000;
    private const int SteadyFilesPerSecond = 100;
    private const int SlowFilesPerTick = 5;
    private const int FastFilesPerTick = 15;
    private const double TicksPerSecond = 10;
    private const int JitterTickCount = 100;
    private const double ToleranceSeconds = 0.01;
    private const double SmoothedToleranceShare = 0.05;
    private static readonly TimeSpan tick = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void Update_DuringWarmUp_HasNoEstimate()
    {
        var estimator = new DeleteEstimator(TotalFiles);
        var estimates = new List<TimeSpan?>();

        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(2); elapsed += tick)
        {
            estimates.Add(estimator.Update(FilesAt(elapsed), elapsed));
        }

        Assert.All(estimates, estimate => Assert.Null(estimate));
    }

    [Fact]
    public void Update_AtASteadyRate_EstimatesTheFilesLeftAtThatRate()
    {
        var estimator = new DeleteEstimator(TotalFiles);
        TimeSpan? remaining = null;
        var end = TimeSpan.FromSeconds(10);

        for (var elapsed = TimeSpan.Zero; elapsed <= end; elapsed += tick)
        {
            remaining = estimator.Update(FilesAt(elapsed), elapsed);
        }

        var expected = (TotalFiles - FilesAt(end)) / (double)SteadyFilesPerSecond;
        Assert.NotNull(remaining);
        Assert.InRange(remaining.Value.TotalSeconds, expected - ToleranceSeconds, expected + ToleranceSeconds);
    }

    [Fact]
    public void Update_WithJitteryReports_StaysNearTheMeanRate()
    {
        var estimator = new DeleteEstimator(TotalFiles);
        var meanFilesPerSecond = (SlowFilesPerTick + FastFilesPerTick) / 2.0 * TicksPerSecond;
        long files = 0;
        var elapsed = TimeSpan.Zero;
        var estimates = new List<double>();

        for (var index = 0; index < JitterTickCount; index++)
        {
            files += index % 2 == 0 ? SlowFilesPerTick : FastFilesPerTick;
            elapsed += tick;
            if (estimator.Update(files, elapsed) is { } remaining)
            {
                estimates.Add(remaining.TotalSeconds * meanFilesPerSecond / (TotalFiles - files));
            }
        }

        // Each estimate, turned back into the rate it assumed, sits near the mean rather than swinging with each report.
        Assert.NotEmpty(estimates);
        Assert.All(estimates, ratio => Assert.InRange(ratio, 1 - SmoothedToleranceShare, 1 + SmoothedToleranceShare));
    }

    [Fact]
    public void Update_WhenDeletingStalls_DropsTheEstimate()
    {
        var estimator = new DeleteEstimator(TotalFiles);
        var steadyEnd = TimeSpan.FromSeconds(5);
        for (var elapsed = TimeSpan.Zero; elapsed <= steadyEnd; elapsed += tick)
        {
            estimator.Update(FilesAt(elapsed), elapsed);
        }

        var stalled = estimator.Update(FilesAt(steadyEnd), steadyEnd + TimeSpan.FromSeconds(6));

        Assert.Null(stalled);
    }

    private static long FilesAt(TimeSpan elapsed)
    {
        return (long)Math.Round(elapsed.TotalSeconds * SteadyFilesPerSecond);
    }
}
