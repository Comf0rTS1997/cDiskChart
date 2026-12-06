using System.Globalization;
using cDiskChart.Services;

namespace cDiskChart.Tests;

public sealed class SizeFormatterTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1024L, "1.00 KB")]
    [InlineData(1536L, "1.50 KB")]
    [InlineData(10239L, "10.0 KB")]
    [InlineData(10240L, "10.0 KB")]
    [InlineData(102399L, "100 KB")]
    [InlineData(102400L, "100 KB")]
    [InlineData(1048575L, "1.00 MB")]
    [InlineData(1048576L, "1.00 MB")]
    [InlineData(1320702444L, "1.23 GB")]
    [InlineData(1099511627776L, "1.00 TB")]
    [InlineData(long.MaxValue, "8.00 EB")]
    public void Format_UsesBinaryUnitsWithThreeSignificantDigits(long bytes, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, SizeFormatter.Format(bytes));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Format_ThrowsForNegativeSize()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SizeFormatter.Format(-1));
    }
}
