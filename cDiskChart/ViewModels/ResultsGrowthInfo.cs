namespace cDiskChart.ViewModels;

/// <summary>Turns a results screen into a growth view whose sizes are the bytes added since PreviousScannedAt.</summary>
public sealed record ResultsGrowthInfo(DateTimeOffset PreviousScannedAt);
