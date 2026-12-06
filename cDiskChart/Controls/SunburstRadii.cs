using System.Windows;

namespace cDiskChart.Controls;

/// <summary>Equal ring thickness keeps slice areas comparable across depths.</summary>
internal readonly record struct SunburstRadii(Point Center, double CenterRadius, double RingThickness, int RingCount)
{
    public const int CenterRing = 0;

    public const int NoRing = -1;

    // Leaves room for the raised hover arc and outlines.
    private const double OuterMargin = 8.0;

    private const double CenterRatio = 0.3;

    private const double DegreesPerRadian = 180.0 / Math.PI;

    public bool IsEmpty => RingThickness <= 0.0 || CenterRadius <= 0.0;

    public double OuterRadius => CenterRadius + (RingThickness * RingCount);

    public static SunburstRadii FromSize(Size size, int ringCount)
    {
        double outer = Math.Max(0.0, (Math.Min(size.Width, size.Height) / 2.0) - OuterMargin);
        double center = outer * CenterRatio;
        double thickness = ringCount > 0 ? (outer - center) / ringCount : 0.0;
        return new SunburstRadii(new Point(size.Width / 2.0, size.Height / 2.0), center, thickness, ringCount);
    }

    /// <summary>Clamps so rings outside the view collapse onto the edges during zooms.</summary>
    public double RadiusAt(double ringPosition)
    {
        return CenterRadius + (Math.Clamp(ringPosition, 0.0, RingCount) * RingThickness);
    }

    public int RingAt(Point point)
    {
        double radius = (point - Center).Length;
        if (radius < CenterRadius)
        {
            return CenterRing;
        }

        if (RingThickness <= 0.0)
        {
            return NoRing;
        }

        int ring = (int)((radius - CenterRadius) / RingThickness) + 1;
        return ring > RingCount ? NoRing : ring;
    }

    public double AngleAt(Point point)
    {
        Vector offset = point - Center;
        return SunburstLayout.NormalizeAngle(Math.Atan2(offset.X, -offset.Y) * DegreesPerRadian);
    }
}
