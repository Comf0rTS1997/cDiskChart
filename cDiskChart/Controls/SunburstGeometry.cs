using System.Windows;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>Stream geometry only, because it is the cheapest geometry to build per frame.</summary>
internal static class SunburstGeometry
{
    private const double RadiansPerDegree = Math.PI / 180.0;

    private const double DegreesPerRadian = 180.0 / Math.PI;

    private const double HalfCircle = 180.0;

    private const double MinRadialExtent = 0.01;

    private const double MinAngularExtent = 0.001;

    public static Point Polar(Point center, double radius, double degrees)
    {
        double radians = degrees * RadiansPerDegree;
        return new Point(center.X + (radius * Math.Sin(radians)), center.Y - (radius * Math.Cos(radians)));
    }

    public static double ArcLength(double radius, double degrees)
    {
        return radius * degrees * RadiansPerDegree;
    }

    public static StreamGeometry CreateFrozen(Point center, SunburstSector sector, double radialInset, double angularInset)
    {
        StreamGeometry geometry = CreateEmpty();
        using (StreamGeometryContext context = geometry.Open())
        {
            AddSector(context, center, sector, radialInset, angularInset);
        }

        geometry.Freeze();
        return geometry;
    }

    public static StreamGeometry CreateEmpty()
    {
        var geometry = new StreamGeometry();
        geometry.FillRule = FillRule.EvenOdd;
        return geometry;
    }

    /// <summary>Angular inset is a pixel distance, so gaps keep the same width at every radius.</summary>
    public static void AddSector(StreamGeometryContext context, Point center, SunburstSector sector, double radialInset, double angularInset)
    {
        double inner = sector.InnerRadius + radialInset;
        double outer = sector.OuterRadius - radialInset;
        if (outer - inner < MinRadialExtent)
        {
            return;
        }

        if (sector.IsFullCircle)
        {
            AddCircle(context, center, outer);
            AddCircle(context, center, inner);
            return;
        }

        double end = sector.StartAngle + sector.SweepAngle;
        double outerInset = angularInset / outer * DegreesPerRadian;
        double outerStart = sector.StartAngle + outerInset;
        double outerEnd = end - outerInset;
        if (outerEnd - outerStart < MinAngularExtent)
        {
            return;
        }

        double innerInset = inner > MinRadialExtent ? angularInset / inner * DegreesPerRadian : 0.0;
        double innerStart = sector.StartAngle + innerInset;
        double innerEnd = end - innerInset;
        if (innerEnd < innerStart)
        {
            // Too narrow at the inner edge: taper to a point instead of crossing over.
            innerStart = sector.StartAngle + (sector.SweepAngle / 2.0);
            innerEnd = innerStart;
        }

        context.BeginFigure(Polar(center, outer, outerStart), true, true);
        context.ArcTo(Polar(center, outer, outerEnd), new Size(outer, outer), 0.0, outerEnd - outerStart > HalfCircle, SweepDirection.Clockwise, true, false);
        context.LineTo(Polar(center, inner, innerEnd), true, false);
        if (innerEnd > innerStart)
        {
            context.ArcTo(Polar(center, inner, innerStart), new Size(inner, inner), 0.0, innerEnd - innerStart > HalfCircle, SweepDirection.Counterclockwise, true, false);
        }
    }

    private static void AddCircle(StreamGeometryContext context, Point center, double radius)
    {
        var top = new Point(center.X, center.Y - radius);
        var bottom = new Point(center.X, center.Y + radius);
        var size = new Size(radius, radius);
        context.BeginFigure(top, true, true);
        context.ArcTo(bottom, size, 0.0, false, SweepDirection.Clockwise, true, false);
        context.ArcTo(top, size, 0.0, false, SweepDirection.Clockwise, true, false);
    }
}
