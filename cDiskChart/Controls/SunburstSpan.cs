namespace cDiskChart.Controls;

/// <summary>Lets animations place a descendant's layout inside its ancestor's wheel.</summary>
public readonly record struct SunburstSpan(double StartAngle, double SweepAngle, int Depth);
