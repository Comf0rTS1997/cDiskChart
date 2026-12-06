using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

/// <summary>The owner must not depend on thread timing, and deleting it must not lose the bytes.</summary>
public sealed class ScanHardLinkTests
{
    private const int LinkedLength = 4000;
    private const int RepeatedScans = 3;
    private const string OwnerPath = @"a\link.bin";
    private const string TargetPath = @"b\target.bin";
    private const string LastPath = @"c\link.bin";

    [ScanHardLinkFact]
    public async Task Scan_GivesBytesToLowestOrdinalPathEveryTime()
    {
        using var directory = CreateLinkedTree();

        for (var scan = 0; scan < RepeatedScans; scan++)
        {
            var root = await ScanAsync(directory.RootPath);

            Assert.False(Find(root, OwnerPath).IsHardLinkDuplicate);
            Assert.Equal(LinkedLength, Find(root, OwnerPath).Size);
            Assert.True(Find(root, TargetPath).IsHardLinkDuplicate);
            Assert.True(Find(root, LastPath).IsHardLinkDuplicate);
            Assert.Equal(LinkedLength, root.Size);
        }
    }

    [ScanHardLinkFact]
    public async Task Detach_OfOwnerPromotesLowestSurvivorAndKeepsTotals()
    {
        using var directory = CreateLinkedTree();
        var root = await ScanAsync(directory.RootPath);
        var survivor = Find(root, TargetPath);
        var changes = new List<FileNode>();
        root.SubtreeChanged += changes.Add;

        Find(root, OwnerPath).Detach();

        Assert.False(survivor.IsHardLinkDuplicate);
        Assert.Equal(LinkedLength, survivor.Size);
        Assert.Equal(LinkedLength, survivor.Parent!.Size);
        Assert.Equal(LinkedLength, root.Size);
        Assert.True(Find(root, LastPath).IsHardLinkDuplicate);
        Assert.Same(survivor.Parent, root.Children[0]);
        Assert.Contains(survivor.Parent, changes);
    }

    [ScanHardLinkFact]
    public async Task Detach_OfDirectoryHoldingOwnerPromotesLinkOutsideIt()
    {
        using var directory = CreateLinkedTree();
        var root = await ScanAsync(directory.RootPath);

        Find(root, "a").Detach();

        Assert.False(Find(root, TargetPath).IsHardLinkDuplicate);
        Assert.Equal(LinkedLength, root.Size);
    }

    [ScanHardLinkFact]
    public async Task Detach_OfEveryLinkPromotesNothingAndFreesTheBytes()
    {
        using var directory = CreateLinkedTree();
        var root = await ScanAsync(directory.RootPath);
        var links = new[] { Find(root, LastPath), Find(root, TargetPath), Find(root, OwnerPath) };

        foreach (var link in links)
        {
            link.Detach();
        }

        Assert.Equal(0, root.Size);
        Assert.Equal(new[] { true, true, false }, links.Select(link => link.IsHardLinkDuplicate));
    }

    private static ScanTestDirectory CreateLinkedTree()
    {
        var directory = new ScanTestDirectory();
        var target = directory.CreateFile(TargetPath, LinkedLength);
        directory.CreateDirectory("a");
        directory.CreateDirectory("c");
        Assert.True(ScanTestNativeMethods.TryCreateHardLink(directory.GetPath(OwnerPath), target));
        Assert.True(ScanTestNativeMethods.TryCreateHardLink(directory.GetPath(LastPath), target));
        return directory;
    }

    private static async Task<FileNode> ScanAsync(string path)
    {
        using var pause = new ScanPauseGate();
        return await new DiskScanner().ScanAsync(path, new ScanRecordingProgress(), pause, CancellationToken.None);
    }

    private static FileNode Find(FileNode root, string relativePath)
    {
        return SunburstTestTree.Find(root, relativePath);
    }
}
