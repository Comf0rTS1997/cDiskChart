using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Snapshots store children in this order so the next scan can match names in one forward merge.</summary>
internal sealed class ScanHistoryNameOrder : IComparer<FileNode>
{
    private ScanHistoryNameOrder()
    {
    }

    public static ScanHistoryNameOrder Instance { get; } = new();

    /// <summary>Windows names match without case; the ordinal tie-break keeps case-only twins in a fixed order.</summary>
    public static int Compare(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var ignoringCase = CompareIgnoringCase(left, right);
        return ignoringCase != 0 ? ignoringCase : left.SequenceCompareTo(right);
    }

    public static int CompareIgnoringCase(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        return left.CompareTo(right, StringComparison.OrdinalIgnoreCase);
    }

    public int Compare(FileNode? x, FileNode? y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Compare(x.Name, y.Name);
    }
}
