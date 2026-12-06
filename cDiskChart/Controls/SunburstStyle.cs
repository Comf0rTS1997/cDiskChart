using System.Windows.Media;
using cDiskChart.Models;

namespace cDiskChart.Controls;

internal enum SunburstFillKind
{
    Category,
    Branch,
    SmallItems,
    Hidden,
}

internal readonly record struct SunburstStyleKey(SunburstFillKind Kind, FileCategory Category, int Hue, int Ring, int Variant, bool Dimmed);

/// <summary>Opacity is kept apart so the rounding stroke never double-blends over the fill.</summary>
internal sealed record SunburstStyle(Brush Fill, Pen RoundPen, double Opacity);

internal sealed record SunburstStyleGroup(int StyleId, int[] ArcIndices);
