using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Node is null for the merged slice, so tiny items cost one arc instead of thousands.</summary>
public sealed record SunburstArc(FileNode? Node, FileNode Parent, int Ring, double StartAngle, double SweepAngle, int SiblingIndex)
{
    public bool IsMerged => Node is null;

    /// <summary>Free space keeps its angle so used space shows its true share of the drive, but it is never painted.</summary>
    public bool IsBlank => Node is { Category: FileCategory.FreeSpace };

    public double EndAngle => StartAngle + SweepAngle;
}
