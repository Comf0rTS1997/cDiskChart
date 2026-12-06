using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class DriveSpaceInfoTests
{
    private const long ScannedSize = 600;
    private const long TotalBytes = 1000;
    private const long FreeBytes = 300;
    private const long DeletedSize = 50;
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Fact]
    public void AddDriveSynthetics_AddsFreeAndHiddenSpaceToRoot()
    {
        var root = CreateScannedRoot();

        var result = DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes);

        Assert.Same(root, result);
        Assert.Equal(TotalBytes, root.Size);
        var free = Assert.Single(root.Children, child => child.Category == FileCategory.FreeSpace);
        Assert.Equal(FreeBytes, free.Size);
        Assert.True(free.IsSynthetic);
        Assert.Equal(string.Empty, free.FullPath);
        Assert.Equal(0, free.FileCount);
        var hidden = Assert.Single(root.Children, child => child.Category == FileCategory.Hidden);
        Assert.Equal(TotalBytes - FreeBytes - ScannedSize, hidden.Size);
        Assert.Equal(root.Children.OrderByDescending(child => child.Size), root.Children);
    }

    [Fact]
    public void AddDriveSynthetics_OmitsHiddenSpaceWhenScanCoversAllUsedSpace()
    {
        var root = CreateScannedRoot();

        DriveSpaceInfo.AddDriveSynthetics(root, ScannedSize + FreeBytes, FreeBytes);

        Assert.DoesNotContain(root.Children, child => child.Category == FileCategory.Hidden);
        Assert.Equal(ScannedSize + FreeBytes, root.Size);
    }

    [Fact]
    public void AddDriveSynthetics_CapsFreeSpaceAtTotalWhenQuotaBasesDiffer()
    {
        var root = CreateScannedRoot();

        DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, TotalBytes + FreeBytes);

        var free = Assert.Single(root.Children, child => child.Category == FileCategory.FreeSpace);
        Assert.Equal(TotalBytes, free.Size);
        Assert.DoesNotContain(root.Children, child => child.Category == FileCategory.Hidden);
    }

    [Fact]
    public void AddDriveSynthetics_ThrowsWhenCalledTwice()
    {
        var root = CreateScannedRoot();
        DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes);

        Assert.Throws<InvalidOperationException>(() => DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes));
    }

    [Fact]
    public void Refresh_RecomputesHiddenAfterDeleteSoRootStillMatchesCapacity()
    {
        var root = CreateScannedRoot();
        var deleted = FileNode.CreateFile("old.bin", DeletedSize, modified);
        root.AddChild(deleted);
        DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes - DeletedSize);
        var changes = new List<FileNode>();
        root.SubtreeChanged += changes.Add;

        deleted.Detach();
        DriveSpaceInfo.Refresh(root, TotalBytes, FreeBytes - DeletedSize);

        Assert.Equal(TotalBytes, root.Size);
        Assert.Equal(TotalBytes - (FreeBytes - DeletedSize) - ScannedSize, SizeOf(root, FileCategory.Hidden));
        Assert.Equal(root.Children.OrderByDescending(child => child.Size), root.Children);
        Assert.Same(root, changes[^1]);
    }

    [Fact]
    public void Refresh_GrowsFreeSpaceAndDropsOrRestoresEmptyHiddenSpace()
    {
        var root = CreateScannedRoot();
        DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes);

        DriveSpaceInfo.Refresh(root, TotalBytes, TotalBytes - ScannedSize);

        Assert.Equal(TotalBytes - ScannedSize, SizeOf(root, FileCategory.FreeSpace));
        Assert.DoesNotContain(root.Children, child => child.Category == FileCategory.Hidden);
        Assert.Equal(TotalBytes, root.Size);

        DriveSpaceInfo.Refresh(root, TotalBytes, FreeBytes);

        Assert.Equal(TotalBytes - FreeBytes - ScannedSize, SizeOf(root, FileCategory.Hidden));
        Assert.Equal(TotalBytes, root.Size);
    }

    private static long SizeOf(FileNode root, FileCategory category)
    {
        return Assert.Single(root.Children, child => child.Category == category).Size;
    }

    private static FileNode CreateScannedRoot()
    {
        var root = FileNode.CreateRoot(@"X:\", modified);
        root.AddChildUnordered(FileNode.CreateFile("data.bin", ScannedSize, modified));
        root.AggregateSubtree();
        return root;
    }
}
