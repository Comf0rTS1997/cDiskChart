using System.Windows;
using System.Windows.Media;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Static and allocation-light because it runs on every animation frame.</summary>
internal static class SunburstRenderer
{
    public const double GapWidth = 1.5;

    public const double CornerRadius = 2.0;

    public const double RoundPenThickness = CornerRadius * 2.0;

    private const double HalfGap = GapWidth / 2.0;

    // Gaps never eat more than this share of a slice, so thin slices stay visible.
    private const double MaxGapShare = 0.25;

    private const double MinRoundedExtent = (CornerRadius * 2.0) + 1.0;

    private const double MinVisibleThickness = 0.05;

    private const double FullOpacity = 1.0;

    public static void DrawScene(DrawingContext context, SunburstScene scene, SunburstFrame frame, SunburstViewport view, SunburstRadii radii, SunburstPalette palette)
    {
        IReadOnlyList<SunburstArc> arcs = scene.Layout.Arcs;
        foreach (SunburstStyleGroup group in scene.Groups)
        {
            StreamGeometry rounded = SunburstGeometry.CreateEmpty();
            StreamGeometry sharp = SunburstGeometry.CreateEmpty();
            using (StreamGeometryContext roundedContext = rounded.Open())
            {
                using (StreamGeometryContext sharpContext = sharp.Open())
                {
                    foreach (int index in group.ArcIndices)
                    {
                        if (TryProject(arcs[index], frame, view, radii, out SunburstSector sector))
                        {
                            AddArc(roundedContext, sharpContext, radii.Center, sector);
                        }
                    }
                }
            }

            DrawGroup(context, palette[group.StyleId], rounded, sharp);
        }
    }

    public static bool TryProject(SunburstArc arc, SunburstRadii radii, out SunburstSector sector)
    {
        return TryProject(arc, SunburstFrame.Identity, SunburstViewport.Full, radii, out sector);
    }

    public static bool TryProject(SunburstArc arc, SunburstFrame frame, SunburstViewport view, SunburstRadii radii, out SunburstSector sector)
    {
        sector = default;
        double worldStart = frame.StartAngle + (arc.StartAngle * frame.Scale);
        if (!view.TryMapAngles(worldStart, arc.SweepAngle * frame.Scale, out double start, out double sweep))
        {
            return false;
        }

        double ringPosition = arc.Ring + frame.RingOffset - view.RingOffset;
        double inner = radii.RadiusAt(ringPosition - 1.0);
        double outer = radii.RadiusAt(ringPosition);
        if (outer - inner < MinVisibleThickness)
        {
            return false;
        }

        sector = new SunburstSector(inner, outer, start, sweep);
        return true;
    }

    /// <summary>Fill and overlay share one geometry so the hover wash matches the slice edge exactly.</summary>
    public static void DrawEmphasized(DrawingContext context, Point center, SunburstSector sector, SunburstStyle fill, SunburstStyle overlay)
    {
        (double radial, double angular, bool rounded) = ComputeInsets(sector);
        StreamGeometry geometry = SunburstGeometry.CreateFrozen(center, sector, radial, angular);
        DrawLayer(context, fill, geometry, rounded);
        DrawLayer(context, overlay, geometry, rounded);
    }

    public static StreamGeometry CreateOutline(SunburstLayout layout, IEnumerable<FileNode> nodes, SunburstRadii radii)
    {
        StreamGeometry geometry = SunburstGeometry.CreateEmpty();
        using (StreamGeometryContext context = geometry.Open())
        {
            foreach (FileNode node in nodes)
            {
                SunburstArc? arc = layout.FindArc(node);
                if (arc is not null && !arc.IsBlank && TryProject(arc, radii, out SunburstSector sector))
                {
                    SunburstGeometry.AddSector(context, radii.Center, sector, HalfGap, AngularGap(sector));
                }
            }
        }

        geometry.Freeze();
        return geometry;
    }

    public static StreamGeometry CreateOutline(Point center, SunburstSector sector)
    {
        return SunburstGeometry.CreateFrozen(center, sector, HalfGap, AngularGap(sector));
    }

    private static void AddArc(StreamGeometryContext rounded, StreamGeometryContext sharp, Point center, SunburstSector sector)
    {
        (double radial, double angular, bool isRounded) = ComputeInsets(sector);
        SunburstGeometry.AddSector(isRounded ? rounded : sharp, center, sector, radial, angular);
    }

    /// <summary>Shrinks rounded arcs by the corner radius because the round-join stroke grows them back.</summary>
    private static (double Radial, double Angular, bool Rounded) ComputeInsets(SunburstSector sector)
    {
        double angularGap = AngularGap(sector);
        double thickness = sector.OuterRadius - sector.InnerRadius - GapWidth;
        double width = SunburstGeometry.ArcLength(sector.InnerRadius, sector.SweepAngle) - (2.0 * angularGap);
        bool canRound = thickness >= MinRoundedExtent && (sector.IsFullCircle || width >= MinRoundedExtent);
        if (!canRound)
        {
            return (HalfGap, angularGap, false);
        }

        return (HalfGap + CornerRadius, angularGap + CornerRadius, true);
    }

    private static double AngularGap(SunburstSector sector)
    {
        if (sector.IsFullCircle)
        {
            return 0.0;
        }

        return Math.Min(HalfGap, SunburstGeometry.ArcLength(sector.InnerRadius, sector.SweepAngle) * MaxGapShare);
    }

    private static void DrawGroup(DrawingContext context, SunburstStyle style, StreamGeometry rounded, StreamGeometry sharp)
    {
        bool hasRounded = !rounded.IsEmpty();
        bool hasSharp = !sharp.IsEmpty();
        if (!hasRounded && !hasSharp)
        {
            return;
        }

        PushLayer(context, style);
        if (hasRounded)
        {
            rounded.Freeze();
            context.DrawGeometry(style.Fill, style.RoundPen, rounded);
        }

        if (hasSharp)
        {
            sharp.Freeze();
            context.DrawGeometry(style.Fill, null, sharp);
        }

        PopLayer(context, style);
    }

    private static void DrawLayer(DrawingContext context, SunburstStyle style, Geometry geometry, bool rounded)
    {
        PushLayer(context, style);
        context.DrawGeometry(style.Fill, rounded ? style.RoundPen : null, geometry);
        PopLayer(context, style);
    }

    // Opacity is applied to the whole layer so overlapping fill and stroke blend once.
    private static void PushLayer(DrawingContext context, SunburstStyle style)
    {
        if (style.Opacity < FullOpacity)
        {
            context.PushOpacity(style.Opacity);
        }
    }

    private static void PopLayer(DrawingContext context, SunburstStyle style)
    {
        if (style.Opacity < FullOpacity)
        {
            context.Pop();
        }
    }
}
