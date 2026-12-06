using cDiskChart.Models;

namespace cDiskChart.Controls;

internal enum SunburstHitKind
{
    None,
    Center,
    Arc,
}

/// <summary>Merged slices hit as None because they are not interactive.</summary>
internal readonly record struct SunburstHit(SunburstHitKind Kind, FileNode? Node)
{
    public static SunburstHit None => new(SunburstHitKind.None, null);

    public static SunburstHit Center => new(SunburstHitKind.Center, null);

    public bool IsSameTarget(SunburstHit other)
    {
        return Kind == other.Kind && ReferenceEquals(Node, other.Node);
    }
}
