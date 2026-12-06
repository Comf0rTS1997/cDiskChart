namespace cDiskChart.Controls;

/// <summary>Tweening this one window zooms every arc at once, like a camera.</summary>
internal readonly record struct SunburstViewport(double StartAngle, double Span, double RingOffset, double AngleScale)
{
    private const double MinVisibleSweep = 1e-3;

    public static SunburstViewport Full => new(0.0, SunburstLayout.FullCircle, 0.0, 1.0);

    public static SunburstViewport Collapsed => new(0.0, SunburstLayout.FullCircle, 0.0, 0.0);

    public static SunburstViewport Focus(SunburstSpan span)
    {
        return new SunburstViewport(span.StartAngle, span.SweepAngle, span.Depth, 1.0);
    }

    public static SunburstViewport Lerp(SunburstViewport from, SunburstViewport to, double progress)
    {
        return new SunburstViewport(
            Interpolate(from.StartAngle, to.StartAngle, progress),
            Interpolate(from.Span, to.Span, progress),
            Interpolate(from.RingOffset, to.RingOffset, progress),
            Interpolate(from.AngleScale, to.AngleScale, progress));
    }

    /// <summary>Lets an interrupted animation restart from the exact frame on screen.</summary>
    public SunburstViewport Rebase(SunburstFrame drawnFrame, SunburstFrame targetFrame)
    {
        if (drawnFrame.Scale <= 0.0)
        {
            return this;
        }

        double ratio = targetFrame.Scale / drawnFrame.Scale;
        double start = targetFrame.StartAngle - (ratio * (drawnFrame.StartAngle - StartAngle));
        double ringOffset = targetFrame.RingOffset - drawnFrame.RingOffset + RingOffset;
        return new SunburstViewport(start, Span * ratio, ringOffset, AngleScale);
    }

    public bool TryMapAngles(double worldStart, double worldSweep, out double start, out double sweep)
    {
        double scale = SunburstLayout.FullCircle / Span * AngleScale;
        double first = Math.Clamp(worldStart - StartAngle, 0.0, Span);
        double last = Math.Clamp(worldStart + worldSweep - StartAngle, 0.0, Span);
        start = first * scale;
        sweep = (last - first) * scale;
        return sweep > MinVisibleSweep;
    }

    private static double Interpolate(double from, double to, double progress)
    {
        return from + ((to - from) * progress);
    }
}
