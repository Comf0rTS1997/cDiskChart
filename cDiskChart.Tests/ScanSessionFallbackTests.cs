using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

/// <summary>Runs the plain-enumeration path that volumes without FileIdExtdDirectoryInfo use.</summary>
public sealed class ScanSessionFallbackTests
{
    private const int SmallLength = 100;
    private const int LargeLength = 1000;
    private const long OutOfRangeFileTime = 6_000_000_000_000_000_000;
    private const long SparseLogicalLength = 100L * 1024 * 1024;
    private const int WorkerCount = 4;

    [Fact]
    public async Task Fallback_SumsSizesUpNestedDirectories()
    {
        using var directory = new ScanTestDirectory();
        directory.CreateFile(@"a\b\deep.bin", LargeLength);
        directory.CreateFile("top.bin", SmallLength);

        var root = await ScanFallbackAsync(directory.RootPath);

        Assert.Equal(LargeLength + SmallLength, root.Size);
        Assert.Equal(LargeLength, root.Children.Single(child => child.Name == "a").Size);
        Assert.Equal(2, root.FileCount);
    }

    [ScanJunctionFact]
    public async Task Fallback_SkipsJunctionsThroughLinkTarget()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateDirectory("real");
        directory.CreateFile(@"real\data.bin", LargeLength);
        Assert.True(ScanLinkSupport.TryCreateJunction(directory.GetPath("link"), target));

        var root = await ScanFallbackAsync(directory.RootPath);

        Assert.Equal(LargeLength, root.Size);
        Assert.Equal(new[] { "real" }, root.Children.Select(child => child.Name));
    }

    [Fact]
    public async Task Fallback_KeepsFileWithOutOfRangeTimestamp()
    {
        using var directory = new ScanTestDirectory();
        ScanTestNativeMethods.SetRawLastWriteTime(directory.CreateFile("future.bin", SmallLength), OutOfRangeFileTime);

        var root = await ScanFallbackAsync(directory.RootPath);

        var future = Assert.Single(root.Children);
        Assert.Equal(DateTime.MinValue, future.LastModified);
        Assert.Equal(SmallLength, root.Size);
    }

    [ScanSparseFileFact]
    public async Task Fallback_CountsSparseFileAtItsAllocation()
    {
        using var directory = new ScanTestDirectory();
        var sparsePath = directory.GetPath("sparse.bin");
        Assert.True(ScanTestNativeMethods.TryCreateSparseFile(sparsePath, SparseLogicalLength));

        var root = await ScanFallbackAsync(directory.RootPath);

        Assert.Equal(ScanTestNativeMethods.GetAllocatedSize(sparsePath), Assert.Single(root.Children).Size);
        Assert.True(root.Size < SparseLogicalLength);
    }

    [ScanHardLinkFact]
    public async Task Fallback_CountsEveryHardLinkBecauseFileIdsAreUnknown()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateFile("data.bin", LargeLength);
        Assert.True(ScanTestNativeMethods.TryCreateHardLink(directory.GetPath("link.bin"), target));

        var root = await ScanFallbackAsync(directory.RootPath);

        Assert.Equal(2 * LargeLength, root.Size);
        Assert.DoesNotContain(root.Children, child => child.IsHardLinkDuplicate);
    }

    private static async Task<FileNode> ScanFallbackAsync(string path)
    {
        var root = FileNode.CreateRoot(path, Directory.GetLastWriteTime(path));
        using var pause = new ScanPauseGate();
        using var session = new ScanSession(root, new ScanRecordingProgress(), pause, CancellationToken.None, CreateFallbackReader, null, WorkerCount);
        return await session.RunAsync();
    }

    private static IScanDirectorySource CreateFallbackReader()
    {
        return new ScanDirectoryReader(ScanReadMode.Fallback);
    }
}
