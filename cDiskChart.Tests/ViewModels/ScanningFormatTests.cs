using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ScanningFormatTests
{
    [Theory]
    [InlineData(30, "Less than a minute left")]
    [InlineData(100, "About 2 min left")]
    [InlineData(59 * 60, "About 59 min left")]
    [InlineData(65 * 60, "About 1 h 5 min left")]
    public void FormatEta_UsesFriendlyWording(int seconds, string expected)
    {
        var estimate = new ScanningEstimate(true, 0.5, TimeSpan.FromSeconds(seconds), false, 0, 0);

        Assert.Equal(expected, ScanningFormat.FormatEta(estimate));
    }

    [Fact]
    public void FormatEta_WithoutARate_SaysEstimating()
    {
        var estimate = new ScanningEstimate(true, 0.5, null, false, 0, 0);

        Assert.Equal(ScanningFormat.EstimatingText, ScanningFormat.FormatEta(estimate));
    }

    [Fact]
    public void FormatPercent_RoundsDown()
    {
        Assert.Equal(0.99.ToString("P0"), ScanningFormat.FormatPercent(0.9999));
        Assert.Equal(0.42.ToString("P0"), ScanningFormat.FormatPercent(0.4299));
    }

    [Theory]
    [InlineData(0.29)]
    [InlineData(0.57)]
    [InlineData(0.58)]
    public void FormatPercent_IgnoresFloatingPointNoise(double fraction)
    {
        Assert.Equal(fraction.ToString("P0"), ScanningFormat.FormatPercent(fraction));
    }
}
