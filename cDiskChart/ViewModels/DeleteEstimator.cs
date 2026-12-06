namespace cDiskChart.ViewModels;

/// <summary>Pure and clock-free like the scan estimator, so the time-left rules are testable without deleting anything.</summary>
public sealed class DeleteEstimator
{
    // Deleting costs per file rather than per byte, so the rate is files per second across the last few seconds.
    private static readonly TimeSpan rateWindow = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan minimumSignalTime = TimeSpan.FromSeconds(2);

    // A rate near zero would overflow TimeSpan, so such waits count as stalled.
    private static readonly TimeSpan maximumRemaining = TimeSpan.FromDays(1);

    private readonly LinkedList<Sample> samples = new();
    private readonly long totalFiles;

    public DeleteEstimator(long totalFiles)
    {
        this.totalFiles = totalFiles;
    }

    /// <summary>Null until the window holds a stable rate, and again whenever deleting stalls.</summary>
    public TimeSpan? Update(long filesDone, TimeSpan elapsed)
    {
        samples.AddLast(new Sample(elapsed, filesDone));

        // A sample leaves only once the next one still spans the whole window, so the rate always covers it.
        while (samples.First!.Next is { } next && elapsed - next.Value.Elapsed >= rateWindow)
        {
            samples.RemoveFirst();
        }

        var oldest = samples.First!.Value;
        var span = elapsed - oldest.Elapsed;
        if (span < minimumSignalTime)
        {
            return null;
        }

        var filesPerSecond = (filesDone - oldest.Files) / span.TotalSeconds;
        if (filesPerSecond <= 0)
        {
            return null;
        }

        var remainingSeconds = Math.Max(0, totalFiles - filesDone) / filesPerSecond;
        return remainingSeconds > maximumRemaining.TotalSeconds ? null : TimeSpan.FromSeconds(remainingSeconds);
    }

    private readonly record struct Sample(TimeSpan Elapsed, long Files);
}
