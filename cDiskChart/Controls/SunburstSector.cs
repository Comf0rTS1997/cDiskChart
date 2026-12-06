namespace cDiskChart.Controls;

internal readonly record struct SunburstSector(double InnerRadius, double OuterRadius, double StartAngle, double SweepAngle)
{
    private const double FullCircleTolerance = 1e-6;

    public bool IsFullCircle => SweepAngle >= SunburstLayout.FullCircle - FullCircleTolerance;

    public SunburstSector Raise(double offset)
    {
        return this with { OuterRadius = OuterRadius + offset };
    }
}
