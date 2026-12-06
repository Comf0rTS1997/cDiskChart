using cDiskChart.Scanning;

namespace cDiskChart.ViewModels;

/// <summary>Pure and clock-free, so the progress rules are testable without a running scan.</summary>
public sealed class ScanningEstimator
{
    // Never claims 100% before the scanner actually returns.
    public const double MaxFraction = 0.99;

    private const double MinimumSignalFraction = 0.01;
    private const long MinimumSignalDirectories = 64;
    private const double SmoothingFactor = 0.3;
    private const double HalfWeight = 0.5;

    private static readonly TimeSpan minimumSignalTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan rateWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan minimumRemaining = TimeSpan.FromSeconds(1);

    // A rate that decays toward zero while the fraction stands still would overflow TimeSpan, so long waits count as stalled.
    private static readonly TimeSpan maximumRemaining = TimeSpan.FromDays(1);

    private readonly ScanningEstimateBasis basis;
    private double displayedFraction;
    private bool hasSample;
    private TimeSpan sampleElapsed;
    private double sampleFraction;
    private long sampleFiles;
    private long sampleBytes;
    private bool hasRate;
    private bool isTreeTrusted;
    private bool hasFractionRate;
    private double fractionRate;
    private double filesRate;
    private double bytesRate;

    public ScanningEstimator(ScanningEstimateBasis basis)
    {
        this.basis = basis;
    }

    public ScanningEstimateBasis Basis => basis;

    public ScanningEstimate Update(ScanProgress progress, TimeSpan elapsed)
    {
        LatchFraction(progress);
        UpdateRates(progress, elapsed);
        if (!HasSignal(progress, elapsed))
        {
            return Snapshot(false, null, false);
        }

        if (RawFraction(progress) >= 1 || displayedFraction >= MaxFraction)
        {
            return Snapshot(true, null, true);
        }

        if (!hasFractionRate || fractionRate <= 0)
        {
            return Snapshot(true, null, false);
        }

        var remainingSeconds = (1 - displayedFraction) / fractionRate;
        if (remainingSeconds > maximumRemaining.TotalSeconds)
        {
            return Snapshot(true, null, false);
        }

        var remaining = TimeSpan.FromSeconds(remainingSeconds);
        return remaining < minimumRemaining ? Snapshot(true, null, true) : Snapshot(true, remaining, false);
    }

    private void LatchFraction(ScanProgress progress)
    {
        if (!IsTreeKnownEnough(progress))
        {
            return;
        }

        displayedFraction = Math.Max(displayedFraction, Math.Min(RawFraction(progress), MaxFraction));
        if (!isTreeTrusted)
        {
            // The rate starts from the first trusted fraction, not from the zero shown before it.
            isTreeTrusted = true;
            sampleFraction = displayedFraction;
        }
    }

    private double RawFraction(ScanProgress progress)
    {
        return basis.Kind switch
        {
            ScanningEstimateKind.DriveUsage => Ratio(progress.Bytes, basis.ExpectedBytes),
            ScanningEstimateKind.PreviousScan => PreviousScanFraction(progress),
            _ => Ratio(progress.DirectoriesDone, progress.DirectoriesFound),
        };
    }

    // Bytes alone stall on folders of tiny files and files alone on a few huge ones, so both count.
    private double PreviousScanFraction(ScanProgress progress)
    {
        if (basis.ExpectedFiles <= 0)
        {
            return Ratio(progress.Bytes, basis.ExpectedBytes);
        }

        if (basis.ExpectedBytes <= 0)
        {
            return Ratio(progress.Files, basis.ExpectedFiles);
        }

        return (HalfWeight * Ratio(progress.Bytes, basis.ExpectedBytes)) + (HalfWeight * Ratio(progress.Files, basis.ExpectedFiles));
    }

    private static double Ratio(long done, long expected)
    {
        return expected <= 0 ? 0 : (double)done / expected;
    }

    private bool HasSignal(ScanProgress progress, TimeSpan elapsed)
    {
        return elapsed >= minimumSignalTime && displayedFraction >= MinimumSignalFraction && IsTreeKnownEnough(progress);
    }

    // A young directory queue says little about the tree, so folder estimates neither latch nor show before it grows.
    private bool IsTreeKnownEnough(ScanProgress progress)
    {
        return !basis.IsApproximate || progress.DirectoriesDone >= MinimumSignalDirectories;
    }

    private void UpdateRates(ScanProgress progress, TimeSpan elapsed)
    {
        if (!hasSample)
        {
            TakeSample(progress, elapsed);
            return;
        }

        var span = elapsed - sampleElapsed;
        if (span < rateWindow)
        {
            return;
        }

        var seconds = span.TotalSeconds;
        var newFractionRate = (displayedFraction - sampleFraction) / seconds;
        var newFilesRate = (progress.Files - sampleFiles) / seconds;
        var newBytesRate = (progress.Bytes - sampleBytes) / seconds;
        if (isTreeTrusted)
        {
            fractionRate = Smooth(hasFractionRate, fractionRate, newFractionRate);
            hasFractionRate = true;
        }

        filesRate = Smooth(hasRate, filesRate, newFilesRate);
        bytesRate = Smooth(hasRate, bytesRate, newBytesRate);
        hasRate = true;
        TakeSample(progress, elapsed);
    }

    private static double Smooth(bool hasPrevious, double previous, double next)
    {
        return hasPrevious ? (SmoothingFactor * next) + ((1 - SmoothingFactor) * previous) : next;
    }

    private void TakeSample(ScanProgress progress, TimeSpan elapsed)
    {
        hasSample = true;
        sampleElapsed = elapsed;
        sampleFraction = displayedFraction;
        sampleFiles = progress.Files;
        sampleBytes = progress.Bytes;
    }

    private ScanningEstimate Snapshot(bool hasEstimate, TimeSpan? remaining, bool isFinishingUp)
    {
        return new ScanningEstimate(hasEstimate, displayedFraction, remaining, isFinishingUp, filesRate, bytesRate);
    }
}
