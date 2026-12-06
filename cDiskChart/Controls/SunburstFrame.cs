namespace cDiskChart.Controls;

/// <summary>Shares one world frame between two roots so zoom animations line up.</summary>
internal readonly record struct SunburstFrame(double StartAngle, double Scale, int RingOffset)
{
    public static SunburstFrame Identity => new(0.0, 1.0, 0);

    public static SunburstFrame FromSpan(SunburstSpan span)
    {
        return new SunburstFrame(span.StartAngle, span.SweepAngle / SunburstLayout.FullCircle, span.Depth);
    }
}
