namespace cDiskChart.Controls;

/// <summary>One track per scene so outgoing and incoming wheels can move independently.</summary>
internal sealed record SunburstTrack(SunburstScene Scene, SunburstFrame Frame, SunburstViewport Start, SunburstViewport End)
{
    public SunburstViewport ViewAt(double eased)
    {
        return SunburstViewport.Lerp(Start, End, eased);
    }
}
