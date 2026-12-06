using System.Security.AccessControl;
using System.Security.Principal;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class DiskScannerTests
{
    private const int TopFileLength = 50;
    private const int OneFileLength = 100;
    private const int TwoFileLength = 200;
    private const int ThreeFileLength = 300;
    private const int LinkedFileLength = 1000;
    private const long OutOfRangeFileTime = 6_000_000_000_000_000_000;
    private const long NestedTreeDirectories = 4;
    private const long SparseLogicalLength = 100L * 1024 * 1024;

    [Fact]
    public async Task ScanAsync_SumsSizesAndFileCountsUpTheTree()
    {
        using var directory = CreateNestedTree();

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(TopFileLength + OneFileLength + TwoFileLength + ThreeFileLength, root.Size);
        Assert.Equal(4, root.FileCount);
        var a = FindChild(root, "a");
        Assert.Equal(OneFileLength + TwoFileLength + ThreeFileLength, a.Size);
        Assert.Equal(3, a.FileCount);
        var b = FindChild(a, "b");
        Assert.Equal(TwoFileLength + ThreeFileLength, b.Size);
        Assert.Equal(2, b.FileCount);
        Assert.Equal(ThreeFileLength, FindChild(b, "c").Size);
    }

    [Fact]
    public async Task ScanAsync_NestsNodesUnderTheirParentsWithFullPaths()
    {
        using var directory = CreateNestedTree();

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(directory.RootPath, root.FullPath);
        Assert.Null(root.Parent);
        var b = FindChild(FindChild(root, "a"), "b");
        Assert.True(b.IsDirectory);
        Assert.Equal(FileCategory.Folder, b.Category);
        var two = FindChild(b, "two.mp4");
        Assert.Same(b, two.Parent);
        Assert.False(two.IsDirectory);
        Assert.Equal(FileCategory.Video, two.Category);
        Assert.Equal(1, two.FileCount);
        Assert.Equal(directory.GetPath(@"a\b\two.mp4"), two.FullPath);
        Assert.Equal(File.GetLastWriteTime(two.FullPath), two.LastModified);
    }

    [Fact]
    public async Task ScanAsync_SortsChildrenLargestFirst()
    {
        using var directory = new ScanTestDirectory();
        directory.CreateFile("small.bin", TopFileLength);
        directory.CreateFile("large.bin", LinkedFileLength);
        directory.CreateFile(@"middle\inner.bin", ThreeFileLength);

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(new[] { "large.bin", "middle", "small.bin" }, root.Children.Select(child => child.Name));
    }

    [Fact]
    public async Task ScanAsync_KeepsEmptyDirectoriesWithZeroSize()
    {
        using var directory = new ScanTestDirectory();
        directory.CreateDirectory("empty");

        var root = await ScanAsync(directory.RootPath);

        var empty = FindChild(root, "empty");
        Assert.Equal(0, empty.Size);
        Assert.Equal(0, empty.FileCount);
        Assert.Empty(empty.Children);
    }

    [Fact]
    public async Task ScanAsync_ReportsFinalTotalsThroughProgress()
    {
        using var directory = CreateNestedTree();
        var progress = new ScanRecordingProgress();

        using var pause = new ScanPauseGate();
        await new DiskScanner().ScanAsync(directory.RootPath, progress, pause, CancellationToken.None);

        var last = Assert.IsType<ScanProgress>(progress.Last);
        Assert.Equal(4, last.Files);
        Assert.Equal(TopFileLength + OneFileLength + TwoFileLength + ThreeFileLength, last.Bytes);
        Assert.Equal(NestedTreeDirectories, last.DirectoriesFound);
        Assert.Equal(NestedTreeDirectories, last.DirectoriesDone);
    }

    [ScanJunctionFact]
    public async Task ScanAsync_SkipsJunctionsSoTargetsCountOnceAndLoopsEnd()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateDirectory("real");
        directory.CreateFile(@"real\data.bin", LinkedFileLength);
        Assert.True(ScanLinkSupport.TryCreateJunction(directory.GetPath("link"), target));
        Assert.True(ScanLinkSupport.TryCreateJunction(directory.GetPath(@"real\loop"), directory.RootPath));

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(LinkedFileLength, root.Size);
        Assert.Equal(1, root.FileCount);
        Assert.Equal(new[] { "real" }, root.Children.Select(child => child.Name));
        Assert.Equal(new[] { "data.bin" }, FindChild(root, "real").Children.Select(child => child.Name));
    }

    [ScanSymbolicLinkFact]
    public async Task ScanAsync_SkipsDirectorySymbolicLinks()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateDirectory("real");
        directory.CreateFile(@"real\data.bin", LinkedFileLength);
        Assert.True(ScanLinkSupport.TryCreateDirectorySymbolicLink(directory.GetPath("link"), target));

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(LinkedFileLength, root.Size);
        Assert.Equal(new[] { "real" }, root.Children.Select(child => child.Name));
    }

    [ScanOfflineFileFact]
    public async Task ScanAsync_CountsCloudOnlyFilesAsZeroBytes()
    {
        using var directory = new ScanTestDirectory();
        Assert.True(ScanOfflineFileFactAttribute.TryMarkOffline(directory.CreateFile("placeholder.docx", LinkedFileLength)));
        directory.CreateFile("local.bin", OneFileLength);

        var root = await ScanAsync(directory.RootPath);

        var placeholder = FindChild(root, "placeholder.docx");
        Assert.True(placeholder.IsCloudOnly);
        Assert.Equal(0, placeholder.Size);
        Assert.Equal(1, placeholder.FileCount);
        Assert.Equal(FileCategory.Documents, placeholder.Category);
        Assert.False(FindChild(root, "local.bin").IsCloudOnly);
        Assert.Equal(OneFileLength, root.Size);
        Assert.Equal(2, root.FileCount);
    }

    [Fact]
    public async Task ScanAsync_KeepsFileWithOutOfRangeTimestamp()
    {
        using var directory = new ScanTestDirectory();
        ScanTestNativeMethods.SetRawLastWriteTime(directory.CreateFile("future.bin", OneFileLength), OutOfRangeFileTime);
        directory.CreateFile("normal.bin", TwoFileLength);

        var root = await ScanAsync(directory.RootPath);

        Assert.Equal(DateTime.MinValue, FindChild(root, "future.bin").LastModified);
        Assert.Equal(OneFileLength + TwoFileLength, root.Size);
        Assert.Equal(2, root.FileCount);
    }

    [ScanHardLinkFact]
    public async Task ScanAsync_CountsHardLinkedFileBytesOnce()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateFile(@"a\data.bin", LinkedFileLength);
        directory.CreateDirectory("b");
        Assert.True(ScanTestNativeMethods.TryCreateHardLink(directory.GetPath(@"b\link.bin"), target));
        Assert.True(ScanTestNativeMethods.TryCreateHardLink(directory.GetPath(@"a\link2.bin"), target));
        directory.CreateFile(@"c\other.bin", OneFileLength);

        var root = await ScanAsync(directory.RootPath);

        var links = new[] { FindPath(root, @"a\data.bin"), FindPath(root, @"b\link.bin"), FindPath(root, @"a\link2.bin") };
        Assert.Equal(LinkedFileLength + OneFileLength, root.Size);
        Assert.Equal(4, root.FileCount);
        var counted = Assert.Single(links, link => !link.IsHardLinkDuplicate);
        Assert.Equal(LinkedFileLength, counted.Size);
        Assert.All(links.Where(link => link.IsHardLinkDuplicate), link => Assert.Equal(0, link.Size));
        Assert.False(FindPath(root, @"c\other.bin").IsHardLinkDuplicate);
    }

    [ScanSparseFileFact]
    public async Task ScanAsync_CountsSparseFileAtItsAllocation()
    {
        using var directory = new ScanTestDirectory();
        var sparsePath = directory.GetPath("sparse.bin");
        Assert.True(ScanTestNativeMethods.TryCreateSparseFile(sparsePath, SparseLogicalLength));
        directory.CreateFile("dense.bin", OneFileLength);

        var root = await ScanAsync(directory.RootPath);

        var sparse = FindChild(root, "sparse.bin");
        Assert.Equal(ScanTestNativeMethods.GetAllocatedSize(sparsePath), sparse.Size);
        Assert.True(sparse.Size < SparseLogicalLength);
        Assert.Equal(OneFileLength, FindChild(root, "dense.bin").Size);
        Assert.Equal(sparse.Size + OneFileLength, root.Size);
    }

    [Fact]
    public async Task ScanAsync_ReportsMissingPathThroughTheTaskNotSynchronously()
    {
        using var directory = new ScanTestDirectory();

        using var pause = new ScanPauseGate();
        var scan = new DiskScanner().ScanAsync(directory.GetPath("missing"), new ScanRecordingProgress(), pause, CancellationToken.None);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => scan);
    }

    [Fact]
    public async Task ScanAsync_FlagsAccessDeniedDirectoryAndKeepsScanning()
    {
        using var directory = new ScanTestDirectory();
        var lockedPath = directory.CreateDirectory("locked");
        directory.CreateFile(@"locked\secret.bin", OneFileLength);
        directory.CreateFile(@"open\visible.bin", TwoFileLength);
        var lockedInfo = new DirectoryInfo(lockedPath);
        var security = lockedInfo.GetAccessControl();
        var denyListing = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        security.AddAccessRule(denyListing);
        lockedInfo.SetAccessControl(security);
        try
        {
            var root = await ScanAsync(directory.RootPath);

            var locked = FindChild(root, "locked");
            Assert.True(locked.AccessDenied);
            Assert.Empty(locked.Children);
            Assert.False(FindChild(root, "open").AccessDenied);
            Assert.Equal(TwoFileLength, root.Size);
        }
        finally
        {
            security.RemoveAccessRule(denyListing);
            lockedInfo.SetAccessControl(security);
        }
    }

    [Fact]
    public async Task ScanAsync_ThrowsOperationCanceledWhenTokenIsAlreadyCanceled()
    {
        using var directory = CreateNestedTree();
        using var cancellation = new CancellationTokenSource();
        using var pause = new ScanPauseGate();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new DiskScanner().ScanAsync(directory.RootPath, new ScanRecordingProgress(), pause, cancellation.Token));
    }

    private static ScanTestDirectory CreateNestedTree()
    {
        var directory = new ScanTestDirectory();
        directory.CreateFile("top.bin", TopFileLength);
        directory.CreateFile(@"a\one.txt", OneFileLength);
        directory.CreateFile(@"a\b\two.mp4", TwoFileLength);
        directory.CreateFile(@"a\b\c\three.bin", ThreeFileLength);
        return directory;
    }

    private static async Task<FileNode> ScanAsync(string path)
    {
        using var pause = new ScanPauseGate();
        return await new DiskScanner().ScanAsync(path, new ScanRecordingProgress(), pause, CancellationToken.None);
    }

    private static FileNode FindChild(FileNode parent, string name)
    {
        return Assert.Single(parent.Children, child => child.Name == name);
    }

    private static FileNode FindPath(FileNode root, string relativePath)
    {
        return relativePath.Split(Path.DirectorySeparatorChar).Aggregate(root, FindChild);
    }
}
