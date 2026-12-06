using System.Windows;
using cDiskChart.Controls;

namespace cDiskChart.Tests;

public sealed class SunburstRadiiTests
{
    private const int Precision = 6;
    private const int RingCount = 4;
    private const double CenterRadius = 30.0;
    private const double RingThickness = 10.0;
    private const double Epsilon = 1e-3;
    private const double ProbeDistance = 10.0;
    private const double ViewSide = 400.0;
    private const double QuarterTurn = 90.0;
    private const double NearlyFullCircle = 359.9;

    private static readonly SunburstRadii exactRadii = new(new Point(0.0, 0.0), CenterRadius, RingThickness, RingCount);

    [Fact]
    public void RingAt_UsesCenterDiscThenOneRingPerThickness()
    {
        Assert.Equal(SunburstRadii.CenterRing, exactRadii.RingAt(Above(CenterRadius - Epsilon)));
        Assert.Equal(1, exactRadii.RingAt(Above(CenterRadius)));
        Assert.Equal(2, exactRadii.RingAt(Above(CenterRadius + RingThickness)));
        Assert.Equal(RingCount, exactRadii.RingAt(Above(CenterRadius + ((RingCount - 1) * RingThickness))));
        Assert.Equal(SunburstRadii.NoRing, exactRadii.RingAt(Above(exactRadii.OuterRadius + Epsilon)));
    }

    [Fact]
    public void FromSize_CentersTheWheelAndFitsEveryRingInsideTheView()
    {
        var radii = SunburstRadii.FromSize(new Size(ViewSide, ViewSide), RingCount);

        Assert.Equal(new Point(ViewSide / 2.0, ViewSide / 2.0), radii.Center);
        Assert.InRange(radii.OuterRadius, radii.CenterRadius, ViewSide / 2.0);
        Assert.Equal(radii.OuterRadius, radii.CenterRadius + (RingCount * radii.RingThickness), Precision);
        for (var ring = 1; ring <= RingCount; ring++)
        {
            var radius = radii.CenterRadius + ((ring - 1) * radii.RingThickness) + Epsilon;
            Assert.Equal(ring, radii.RingAt(new Point(radii.Center.X, radii.Center.Y - radius)));
        }

        Assert.Equal(SunburstRadii.NoRing, radii.RingAt(new Point(radii.Center.X, radii.Center.Y - radii.OuterRadius - Epsilon)));
    }

    [Fact]
    public void AngleAt_StartsAtTwelveOClockAndRunsClockwiseBelowFullCircle()
    {
        var justLeftOfTop = exactRadii.AngleAt(new Point(-Epsilon, -ProbeDistance));

        Assert.Equal(0.0, exactRadii.AngleAt(new Point(0.0, -ProbeDistance)), Precision);
        Assert.Equal(QuarterTurn, exactRadii.AngleAt(new Point(ProbeDistance, 0.0)), Precision);
        Assert.Equal(2 * QuarterTurn, exactRadii.AngleAt(new Point(0.0, ProbeDistance)), Precision);
        Assert.Equal(3 * QuarterTurn, exactRadii.AngleAt(new Point(-ProbeDistance, 0.0)), Precision);
        Assert.InRange(justLeftOfTop, NearlyFullCircle, SunburstLayout.FullCircle);
        Assert.NotEqual(SunburstLayout.FullCircle, justLeftOfTop);
    }

    private static Point Above(double radius)
    {
        return new Point(0.0, -radius);
    }
}
