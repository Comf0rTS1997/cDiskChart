using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Root is an aggregated tree rebuilt from a snapshot, without modified dates, access-denied, cloud or hard-link facts.</summary>
public sealed record ScanHistorySavedTree(FileNode Root, DateTimeOffset ScannedAt);
