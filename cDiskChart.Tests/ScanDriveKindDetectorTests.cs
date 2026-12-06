using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanDriveKindDetectorTests
{
    [Fact]
    public void Detect_AnswersForTheRepositoryDrive()
    {
        using var directory = new ScanTestDirectory();

        var kind = ScanDriveKindDetector.Detect(directory.RootPath);

        Assert.True(Enum.IsDefined(kind));
    }

    [Theory]
    [InlineData(@"\\server\share\folder")]
    [InlineData(@"\\?\UNC\server\share\folder")]
    public void Detect_TreatsNetworkPathsAsUnknownWithoutQueryingThem(string path)
    {
        Assert.Equal(ScanDriveKind.Unknown, ScanDriveKindDetector.Detect(path));
    }
}
