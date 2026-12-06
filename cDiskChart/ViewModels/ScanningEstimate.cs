namespace cDiskChart.ViewModels;

/// <summary>Remaining is null whenever no honest time exists: still estimating, stalled or finishing up.</summary>
public sealed record ScanningEstimate(
    bool HasEstimate,
    double Fraction,
    TimeSpan? Remaining,
    bool IsFinishingUp,
    double FilesPerSecond,
    double BytesPerSecond);
