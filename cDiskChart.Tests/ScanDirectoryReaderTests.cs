using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanDirectoryReaderTests : IClassFixture<ScanManyFilesFixture>
{
    private const int ErrorInvalidLevel = 124;
    private const int ErrorUnexpectedNetworkError = 59;

    private readonly ScanManyFilesFixture manyFiles;

    public ScanDirectoryReaderTests(ScanManyFilesFixture manyFiles)
    {
        this.manyFiles = manyFiles;
    }

    [Fact]
    public void Read_CollectsEveryEntryAcrossSeveralBuffers()
    {
        var queries = 0;
        var reader = new ScanDirectoryReader(ScanReadMode.Extended, (handle, buffer) =>
        {
            queries++;
            return ScanDirectoryReader.QueryNative(handle, buffer);
        });

        reader.Read(manyFiles.RootPath, CancellationToken.None);

        Assert.Equal(ScanManyFilesFixture.FileCount, reader.Entries.Count);
        Assert.Equal(ScanManyFilesFixture.FileCount, reader.Entries.Select(entry => entry.Name).Distinct().Count());
        Assert.True(queries > 2, $"Expected several buffers, got {queries} queries.");
        Assert.All(reader.Entries, entry => Assert.NotEqual(UInt128.Zero, entry.FileId));
    }

    [Fact]
    public void Read_FallsBackToPlainEnumerationWhenTheFirstQueryIsRefused()
    {
        var queries = 0;
        var reader = new ScanDirectoryReader(ScanReadMode.Extended, (handle, buffer) =>
        {
            queries++;
            return ErrorInvalidLevel;
        });

        reader.Read(manyFiles.RootPath, CancellationToken.None);
        reader.Read(manyFiles.RootPath, CancellationToken.None);

        Assert.Equal(1, queries);
        Assert.Equal(ScanManyFilesFixture.FileCount, reader.Entries.Count);
        Assert.All(reader.Entries, entry => Assert.Equal(UInt128.Zero, entry.FileId));
    }

    [Fact]
    public void Read_KeepsEntriesReadBeforeAMidDirectoryFailure()
    {
        var queries = 0;
        var reader = new ScanDirectoryReader(ScanReadMode.Extended, (handle, buffer) =>
        {
            queries++;
            return queries == 1 ? ScanDirectoryReader.QueryNative(handle, buffer) : ErrorUnexpectedNetworkError;
        });

        Assert.Throws<IOException>(() => reader.Read(manyFiles.RootPath, CancellationToken.None));

        Assert.InRange(reader.Entries.Count, 1, ScanManyFilesFixture.FileCount - 1);
    }

    [Fact]
    public void Read_ThrowsForMissingDirectoryWithNoEntries()
    {
        var reader = new ScanDirectoryReader(ScanReadMode.Extended);

        Assert.ThrowsAny<IOException>(() => reader.Read(Path.Combine(manyFiles.RootPath, "missing"), CancellationToken.None));
        Assert.Empty(reader.Entries);
    }
}
