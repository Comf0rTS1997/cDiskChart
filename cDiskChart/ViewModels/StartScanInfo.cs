namespace cDiskChart.ViewModels;

/// <summary>When a location was scanned and how much it held, so its home row can re-word its age later; the size is null when an old snapshot did not record it.</summary>
public sealed record StartScanInfo(DateTimeOffset ScannedAt, long? ScannedBytes);
