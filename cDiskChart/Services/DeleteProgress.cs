namespace cDiskChart.Services;

/// <summary>What a permanent delete has removed so far; folders are not counted, as the scan counts only files.</summary>
public readonly record struct DeleteProgress(long Files, long Bytes);
