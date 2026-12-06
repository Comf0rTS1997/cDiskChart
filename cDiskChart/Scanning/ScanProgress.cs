using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>Directory counts let the UI estimate progress when no byte total is known up front.</summary>
public sealed record ScanProgress(long Files, long Bytes, string CurrentPath, long DirectoriesDone, long DirectoriesFound)
{
    /// <summary>A new folder-level snapshot about once a second while the walk runs, else null; the receiver owns it.</summary>
    public FileNode? Preview { get; init; }
}
