using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Root is an ordinary aggregated tree whose sizes are the bytes added since PreviousScannedAt.</summary>
public sealed record ScanHistoryDiff(FileNode Root, DateTimeOffset PreviousScannedAt);
