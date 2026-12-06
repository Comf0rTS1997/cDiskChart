using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanEntryTests
{
    private const long CloudLength = 4096;
    private const uint CloudReparseTag = 0x9000601A;
    private const uint DedupReparseTag = 0x80000013;
    private const uint WslSymbolicLinkTag = 0xA000001D;
    private const uint AppExecLinkTag = 0x8000001B;
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Theory]
    [InlineData(ScanEntry.RecallOnDataAccess)]
    [InlineData(ScanEntry.RecallOnOpen)]
    [InlineData(FileAttributes.Offline)]
    [InlineData(FileAttributes.ReparsePoint | ScanEntry.RecallOnDataAccess)]
    public void IsCloudOnly_IsTrueForFilesWithRecallOrOfflineAttributes(FileAttributes attributes)
    {
        Assert.True(CreateEntry(false, attributes).IsCloudOnly);
    }

    [Theory]
    [InlineData(FileAttributes.Normal, false)]
    [InlineData(FileAttributes.Archive | FileAttributes.ReparsePoint, false)]
    [InlineData(ScanEntry.RecallOnDataAccess, true)]
    public void IsCloudOnly_IsFalseForLocalFilesAndDirectories(FileAttributes attributes, bool isDirectory)
    {
        Assert.False(CreateEntry(isDirectory, attributes).IsCloudOnly);
    }

    [Theory]
    [InlineData(6_000_000_000_000_000_000)]
    [InlineData(-1)]
    [InlineData(long.MaxValue)]
    public void FromFileTime_MapsOutOfRangeValuesToMinValue(long fileTime)
    {
        Assert.Equal(DateTime.MinValue, ScanEntry.FromFileTime(fileTime));
    }

    [Fact]
    public void FromFileTime_ConvertsValidValuesToLocalTime()
    {
        var expected = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        Assert.Equal(expected.ToLocalTime(), ScanEntry.FromFileTime(expected.ToFileTimeUtc()));
    }

    [Theory]
    [InlineData(ScanEntry.SymbolicLinkTag, true)]
    [InlineData(ScanEntry.MountPointTag, true)]
    [InlineData(WslSymbolicLinkTag, true)]
    [InlineData(CloudReparseTag, false)]
    [InlineData(ScanEntry.WofTag, false)]
    [InlineData(DedupReparseTag, false)]
    [InlineData(AppExecLinkTag, false)]
    public void HasLinkTag_IsTrueOnlyForNameSurrogates(uint reparseTag, bool expected)
    {
        var entry = CreateEntry(true, FileAttributes.Directory | FileAttributes.ReparsePoint) with { ReparseTag = reparseTag };

        Assert.Equal(expected, entry.HasLinkTag);
    }

    private static ScanEntry CreateEntry(bool isDirectory, FileAttributes attributes)
    {
        return new ScanEntry("entry", isDirectory, CloudLength, modified, attributes, ScanEntry.UnknownReparseTag, UInt128.Zero);
    }
}
