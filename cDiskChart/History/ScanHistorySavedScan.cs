namespace cDiskChart.History;

/// <summary>The header facts of one saved snapshot; ScannedBytes is null when a version 1 snapshot did not record it.</summary>
public sealed record ScanHistorySavedScan(string RootPath, DateTimeOffset ScannedAt, long? ScannedBytes);
