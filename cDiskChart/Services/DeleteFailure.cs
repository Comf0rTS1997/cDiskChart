namespace cDiskChart.Services;

/// <summary>One entry a delete could not remove, with the system's reason.</summary>
public sealed record DeleteFailure(string Path, string Message);
