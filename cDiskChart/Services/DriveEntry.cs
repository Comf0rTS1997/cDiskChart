namespace cDiskChart.Services;

public sealed record DriveEntry(string Root, string Label, long Total, long Free, string DriveType);
