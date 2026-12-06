using System.Windows;
using System.Windows.Media;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Interns arc styles so a whole wheel draws with a few dozen brushes and pens.</summary>
internal sealed class SunburstPalette
{
    private const double RingShadeStep = 0.07;

    private const double MinRingShade = 0.6;

    private const double VariantLighten = 0.08;

    private const double BranchSaturation = 0.62;

    private const double BranchSaturationStep = 0.05;

    private const double BranchVariantSaturation = 0.06;

    private const double MinBranchSaturation = 0.25;

    private const double BranchLightness = 0.56;

    private const double BranchLightnessStep = 0.04;

    private const double BranchVariantLightness = 0.06;

    private const double MinBranchLightness = 0.3;

    private const double DimFactor = 0.22;

    private const double FullOpacity = 1.0;

    private const int FirstRing = 1;

    private readonly Dictionary<SunburstStyleKey, int> idByKey = [];

    private readonly List<SunburstStyle> styles = [];

    private readonly Brush smallItemsBrush;

    private readonly Brush hiddenSpaceBrush;

    public SunburstPalette(Brush smallItemsBrush, Brush hiddenSpaceBrush)
    {
        this.smallItemsBrush = smallItemsBrush;
        this.hiddenSpaceBrush = hiddenSpaceBrush;
    }

    public SunburstStyle this[int styleId] => styles[styleId];

    public static SunburstStyle CreateStyle(Brush brush)
    {
        return CreateStyle(brush, FullOpacity);
    }

    public int GetStyleId(SunburstStyleKey key)
    {
        if (idByKey.TryGetValue(key, out int existing))
        {
            return existing;
        }

        int id = styles.Count;
        styles.Add(CreateStyle(ResolveBrush(key), key.Dimmed ? DimFactor : FullOpacity));
        idByKey.Add(key, id);
        return id;
    }

    private static SunburstStyle CreateStyle(Brush brush, double opacityFactor)
    {
        (Brush fill, double opacity) = SplitOpacity(brush);
        var pen = new Pen(fill, SunburstRenderer.RoundPenThickness);
        pen.LineJoin = PenLineJoin.Round;
        FreezeIfPossible(pen);
        return new SunburstStyle(fill, pen, opacity * opacityFactor);
    }

    private static (Brush Fill, double Opacity) SplitOpacity(Brush brush)
    {
        if (brush is SolidColorBrush solid)
        {
            var opaque = new SolidColorBrush(SunburstColors.Opaque(solid.Color));
            opaque.Freeze();
            return (opaque, solid.Opacity * SunburstColors.Alpha(solid.Color));
        }

        Brush copy = brush.CloneCurrentValue();
        copy.Opacity = FullOpacity;
        FreezeIfPossible(copy);
        return (copy, brush.Opacity);
    }

    private static Brush CreateCategoryBrush(FileCategory category, int ring, int variant)
    {
        double shade = Math.Max(MinRingShade, FullOpacity - (RingShadeStep * (ring - FirstRing)));
        Color color = SunburstColors.Scale(FileCategoryInfo.GetColor(category), shade);
        if (variant > 0)
        {
            // Alternating siblings differ slightly so same-category neighbours stay distinguishable.
            color = SunburstColors.Lighten(color, VariantLighten);
        }

        return CreateFrozen(color);
    }

    // Outer rings get calmer and darker so the branch hue reads strongest near the center.
    private static Brush CreateBranchBrush(int hue, int ring, int variant)
    {
        int depth = ring - FirstRing;
        double saturation = Math.Max(MinBranchSaturation, BranchSaturation - (BranchSaturationStep * depth) - (BranchVariantSaturation * variant));
        double lightness = Math.Max(MinBranchLightness, BranchLightness - (BranchLightnessStep * depth)) + (BranchVariantLightness * variant);
        return CreateFrozen(SunburstColors.FromHsl(hue, saturation, lightness));
    }

    private static Brush CreateFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static void FreezeIfPossible(Freezable freezable)
    {
        if (freezable.CanFreeze)
        {
            freezable.Freeze();
        }
    }

    private Brush ResolveBrush(SunburstStyleKey key)
    {
        return key.Kind switch
        {
            SunburstFillKind.SmallItems => smallItemsBrush,
            SunburstFillKind.Hidden => hiddenSpaceBrush,
            SunburstFillKind.Branch => CreateBranchBrush(key.Hue, key.Ring, key.Variant),
            _ => CreateCategoryBrush(key.Category, key.Ring, key.Variant),
        };
    }
}
