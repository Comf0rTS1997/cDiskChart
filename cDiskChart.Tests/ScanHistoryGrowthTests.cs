using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.Scanning;
using Tree = cDiskChart.Tests.SunburstTestTree;

namespace cDiskChart.Tests;

public sealed class ScanHistoryGrowthTests
{
    private const string RootPath = @"X:\data";
    private const long DriveTotal = 100_000;
    private static readonly DateTimeOffset firstScan = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset secondScan = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTime newerModified = new(2026, 3, 2, 7, 30, 0, DateTimeKind.Local);

    [Fact]
    public void CompareAndSave_CountsOnlyAddedBytesAndAggregatesFolders()
    {
        var before = Tree.Root(
            RootPath,
            Tree.Dir("docs", Tree.File("grow.txt", 100), Tree.File("same.txt", 50), Tree.File("shrink.txt", 80), Tree.File("gone.txt", 20)),
            Tree.Dir("stable", Tree.File("s.txt", 5)),
            Tree.Dir("removed", Tree.File("a.bin", 10)),
            Tree.File("top.bin", 1000));
        var after = Tree.Root(
            RootPath,
            Tree.Dir("docs", Tree.File("grow.txt", 160), Tree.File("same.txt", 50), Tree.File("shrink.txt", 30), Tree.File("added.txt", 25)),
            Tree.Dir("stable", Tree.File("s.txt", 5)),
            Tree.Dir("fresh", Tree.File("one.bin", 7), Tree.File("zero.bin", 0), Tree.Dir("empty"), Tree.Dir("sub", Tree.File("two.bin", 3))),
            Tree.File("top.bin", 1000));

        var growth = Compare(before, after).Root;

        Assert.Equal(95, growth.Size);
        Assert.Equal(4, growth.FileCount);
        Assert.Equal(new[] { "docs", "fresh" }, Names(growth));
        Assert.Equal(new[] { "grow.txt", "added.txt" }, Names(Tree.Find(growth, "docs")));
        Assert.Equal(60, Tree.Find(growth, @"docs\grow.txt").Size);
        Assert.Equal(25, Tree.Find(growth, @"docs\added.txt").Size);
        Assert.Equal(85, Tree.Find(growth, "docs").Size);
        Assert.Equal(new[] { "one.bin", "sub" }, Names(Tree.Find(growth, "fresh")));
        Assert.Equal(10, Tree.Find(growth, "fresh").Size);
        Assert.Equal(3, Tree.Find(growth, @"fresh\sub\two.bin").Size);
    }

    [Fact]
    public void CompareAndSave_GrowthRootIsAParentlessFolderAtTheNewRoot()
    {
        var before = Tree.Root(RootPath, Tree.File("a.txt", 1));
        var after = Tree.Root(RootPath, Tree.File("a.txt", 1));

        var growth = Compare(before, after).Root;

        Assert.Equal(RootPath, growth.FullPath);
        Assert.Equal("data", growth.Name);
        Assert.True(growth.IsDirectory);
        Assert.Null(growth.Parent);
        Assert.Equal(after.LastModified, growth.LastModified);
        Assert.Empty(growth.Children);
        Assert.Equal(0, growth.Size);
    }

    [Fact]
    public void CompareAndSave_GrowthFileTakesNewTimestampAndCategoryFromName()
    {
        var before = Tree.Root(RootPath, Tree.File("movie.mp4", 100));
        var after = Tree.Root(RootPath, FileNode.CreateFile("movie.mp4", 300, newerModified));

        var grown = Assert.Single(Compare(before, after).Root.Children);

        Assert.Equal(200, grown.Size);
        Assert.Equal(1, grown.FileCount);
        Assert.Equal(newerModified, grown.LastModified);
        Assert.Equal(FileCategoryInfo.FromFileName("movie.mp4"), grown.Category);
    }

    [Fact]
    public void CompareAndSave_TypeChangeCountsAsNewAndKeepsLaterSiblingsAligned()
    {
        var before = Tree.Root(
            RootPath,
            Tree.File("cache", 100),
            Tree.Dir("logs", Tree.Dir("deep", Tree.File("x.log", 50)), Tree.File("y.log", 5)),
            Tree.File("zeta.txt", 10));
        var after = Tree.Root(
            RootPath,
            Tree.Dir("cache", Tree.File("c.bin", 30)),
            Tree.File("logs", 40),
            Tree.File("zeta.txt", 15));

        var growth = Compare(before, after).Root;

        Assert.Equal(30, Tree.Find(growth, @"cache\c.bin").Size);
        Assert.Equal(40, Tree.Find(growth, "logs").Size);
        Assert.False(Tree.Find(growth, "logs").IsDirectory);
        Assert.Equal(5, Tree.Find(growth, "zeta.txt").Size);
        Assert.Equal(75, growth.Size);
    }

    [Fact]
    public void CompareAndSave_SkipsDeletedSubtreesBetweenAndAfterMatchedNames()
    {
        var before = Tree.Root(
            RootPath,
            Tree.Dir("aaa", Tree.Dir("x", Tree.File("y", 5), Tree.Dir("z", Tree.File("w", 1)))),
            Tree.Dir("mmm", Tree.File("keep.txt", 10), Tree.Dir("old", Tree.File("o", 1))),
            Tree.File("nnn", 4),
            Tree.Dir("zzz", Tree.Dir("q", Tree.File("r", 2))));
        var after = Tree.Root(
            RootPath,
            Tree.Dir("mmm", Tree.File("keep.txt", 12)),
            Tree.File("nnn", 9));

        var growth = Compare(before, after).Root;

        Assert.Equal(2, Tree.Find(growth, @"mmm\keep.txt").Size);
        Assert.Equal(5, Tree.Find(growth, "nnn").Size);
        Assert.Equal(7, growth.Size);
    }

    [Fact]
    public void CompareAndSave_MatchesNamesIgnoringCase()
    {
        var before = Tree.Root(RootPath, Tree.File("Report.DOCX", 100), Tree.Dir("Photos", Tree.File("a.jpg", 10)));
        var after = Tree.Root(RootPath, Tree.File("report.docx", 150), Tree.Dir("PHOTOS", Tree.File("A.JPG", 10), Tree.File("b.jpg", 5)));

        var growth = Compare(before, after).Root;

        Assert.Equal(50, Tree.Find(growth, "report.docx").Size);
        Assert.Equal(new[] { "b.jpg" }, Names(Tree.Find(growth, "PHOTOS")));
        Assert.Equal(55, growth.Size);
    }

    [Fact]
    public void CompareAndSave_PairsCaseOnlyTwinsInOrdinalOrder()
    {
        var before = Tree.Root(RootPath, Tree.File("a.txt", 10), Tree.File("A.txt", 20));
        var after = Tree.Root(RootPath, Tree.File("A.txt", 25), Tree.File("a.txt", 10));

        var growth = Compare(before, after).Root;

        var grown = Assert.Single(growth.Children);
        Assert.Equal("A.txt", grown.Name);
        Assert.Equal(5, grown.Size);
    }

    [Fact]
    public void CompareAndSave_ToleratesACaseOnlyTwinAppearing()
    {
        var before = Tree.Root(RootPath, Tree.File("a.txt", 10), Tree.File("b.txt", 1));
        var after = Tree.Root(RootPath, Tree.File("a.txt", 10), Tree.File("A.txt", 10), Tree.File("b.txt", 1));

        var growth = Compare(before, after).Root;

        Assert.Equal(10, growth.Size);
        Assert.Equal(1, growth.FileCount);
    }

    [Fact]
    public void CompareAndSave_IgnoresFreeAndHiddenSpace()
    {
        var before = DriveSpaceInfo.AddDriveSynthetics(Tree.Root(RootPath, Tree.File("a.bin", 100)), DriveTotal, 50_000);
        var after = DriveSpaceInfo.AddDriveSynthetics(Tree.Root(RootPath, Tree.File("a.bin", 100), Tree.File("b.bin", 40)), DriveTotal, 60_000);

        var growth = Compare(before, after).Root;

        var grown = Assert.Single(growth.Children);
        Assert.Equal("b.bin", grown.Name);
        Assert.Equal(40, growth.Size);
        Assert.DoesNotContain(Tree.SelfAndDescendants(growth), node => node.IsSynthetic);
    }

    [Fact]
    public void CompareAndSave_ZeroSizeFilesNeverCount()
    {
        var before = Tree.Root(RootPath, Tree.File("same.bin", 0));
        var after = Tree.Root(RootPath, Tree.File("same.bin", 0), Tree.CloudFile("cloud.docx"), Tree.Dir("only-empty", Tree.File("e", 0)));

        var growth = Compare(before, after).Root;

        Assert.Empty(growth.Children);
        Assert.Equal(0, growth.FileCount);
    }

    private static ScanHistoryDiff Compare(FileNode before, FileNode after)
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        Assert.Null(store.CompareAndSave(before, firstScan, CancellationToken.None));
        var diff = store.CompareAndSave(after, secondScan, CancellationToken.None);
        Assert.NotNull(diff);
        return diff;
    }

    private static string[] Names(FileNode node)
    {
        return node.Children.Select(child => child.Name).ToArray();
    }
}
