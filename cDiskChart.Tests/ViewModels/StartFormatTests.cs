using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class StartFormatTests
{
    private const long ScannedBytes = 412_000;

    [Theory]
    [InlineData(20, "just now")]
    [InlineData(5 * 60, "5 min ago")]
    [InlineData(3 * 3600, "3 h ago")]
    [InlineData(2 * 86400, "2 d ago")]
    public void FormatAge_UsesShortRelativeWording(int seconds, string expected)
    {
        Assert.Equal(expected, StartFormat.FormatAge(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void FormatScanned_WithASize_NamesAgeAndSize()
    {
        Assert.Equal("Scanned 5 min ago · " + SizeFormatter.Format(ScannedBytes), StartFormat.FormatScanned(TimeSpan.FromMinutes(5), ScannedBytes));
    }

    [Fact]
    public void FormatScanned_WithoutASize_NamesOnlyTheAge()
    {
        Assert.Equal("Scanned 2 d ago", StartFormat.FormatScanned(TimeSpan.FromDays(2), null));
    }
}
