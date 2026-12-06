using cDiskChart.Controls;
using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class SunburstLayoutTests
{
    private const int Precision = 6;
    private const int TwoRings = 2;
    private const long LargeSize = 600;
    private const long MediumSize = 300;
    private const long SmallFileSize = 98;
    private const long TinySize = 1;
    private const int MaxRingsForEdgeCases = 5;
    private const long BigSize = 10000;
    private const long TinyASize = 3;
    private const long TinyBSize = 2;
    private const long TinyCSize = 1;
    private const double DegreesPerByte = SunburstLayout.FullCircle / (LargeSize + MediumSize + SmallFileSize + TinySize + TinySize);
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Fact]
    public void Build_LaysOutFirstRingProportionallyAndMergesTinySlices()
    {
        var tree = TestTree.Create();

        var ring = SunburstLayout.Build(tree.Root, TwoRings).GetRing(1);

        Assert.Equal(3, ring.Count);
        AssertArc(ring[0], tree.Folder, 0.0, (LargeSize + MediumSize) * DegreesPerByte);
        AssertArc(ring[1], tree.SmallFile, (LargeSize + MediumSize) * DegreesPerByte, SmallFileSize * DegreesPerByte);
        Assert.True(ring[2].IsMerged);
        Assert.Equal(2 * TinySize * DegreesPerByte, ring[2].SweepAngle, Precision);
        Assert.Equal(SunburstLayout.FullCircle, ring[2].EndAngle, Precision);
    }

    [Fact]
    public void Build_NestsChildArcsInsideTheirParentSpan()
    {
        var tree = TestTree.Create();

        var ring = SunburstLayout.Build(tree.Root, TwoRings).GetRing(TwoRings);

        Assert.Equal(2, ring.Count);
        AssertArc(ring[0], tree.Large, 0.0, LargeSize * DegreesPerByte);
        AssertArc(ring[1], tree.Medium, LargeSize * DegreesPerByte, MediumSize * DegreesPerByte);
        Assert.All(ring, arc => Assert.Same(tree.Folder, arc.Parent));
    }

    [Fact]
    public void Build_StopsAtMaxRings()
    {
        var tree = TestTree.Create();

        var layout = SunburstLayout.Build(tree.Root, 1);

        Assert.Empty(layout.GetRing(TwoRings));
        Assert.All(layout.Arcs, arc => Assert.Equal(1, arc.Ring));
        Assert.Null(layout.FindArc(tree.Large));
    }

    [Fact]
    public void FindArc_ByAngleReturnsTheSliceUnderThatAngle()
    {
        var tree = TestTree.Create();
        var layout = SunburstLayout.Build(tree.Root, TwoRings);
        var smallFileMiddle = (LargeSize + MediumSize + (SmallFileSize / 2.0)) * DegreesPerByte;

        Assert.Same(tree.Folder, layout.FindArc(1, 1.0)?.Node);
        Assert.Same(tree.SmallFile, layout.FindArc(1, smallFileMiddle)?.Node);
        Assert.Same(tree.SmallFile, layout.FindArc(1, smallFileMiddle - SunburstLayout.FullCircle)?.Node);
        Assert.True(layout.FindArc(1, SunburstLayout.FullCircle - (TinySize * DegreesPerByte))?.IsMerged);
        Assert.Same(tree.Medium, layout.FindArc(TwoRings, (LargeSize + 1) * DegreesPerByte)?.Node);
        Assert.Null(layout.FindArc(TwoRings, smallFileMiddle));
    }

    [Fact]
    public void FindSpan_MatchesTheBuiltArcOfADescendant()
    {
        var tree = TestTree.Create();
        var arc = SunburstLayout.Build(tree.Root, TwoRings).FindArc(tree.Medium)!;

        var span = Assert.NotNull(SunburstLayout.FindSpan(tree.Root, tree.Medium));

        Assert.Equal(arc.StartAngle, span.StartAngle, Precision);
        Assert.Equal(arc.SweepAngle, span.SweepAngle, Precision);
        Assert.Equal(TwoRings, span.Depth);
        Assert.Null(SunburstLayout.FindSpan(tree.Folder, tree.SmallFile));
    }

    [Fact]
    public void FindSpan_PlacesTinyChildInsideMergedArcAfterEarlierTinySiblings()
    {
        var root = SunburstTestTree.Root(
            @"X:\merged",
            SunburstTestTree.File("big.bin", BigSize),
            SunburstTestTree.File("tinyA.bin", TinyASize),
            SunburstTestTree.File("tinyB.bin", TinyBSize),
            SunburstTestTree.File("tinyC.bin", TinyCSize));
        var merged = Assert.Single(SunburstLayout.Build(root, TwoRings).Arcs, arc => arc.IsMerged);
        var degreesPerByte = SunburstLayout.FullCircle / root.Size;

        var first = Assert.NotNull(SunburstLayout.FindSpan(root, SunburstTestTree.Find(root, "tinyA.bin")));
        var last = Assert.NotNull(SunburstLayout.FindSpan(root, SunburstTestTree.Find(root, "tinyC.bin")));

        Assert.Equal(merged.StartAngle, first.StartAngle, Precision);
        Assert.Equal(merged.StartAngle + ((TinyASize + TinyBSize) * degreesPerByte), last.StartAngle, Precision);
        Assert.Equal(TinyCSize * degreesPerByte, last.SweepAngle, Precision);
        Assert.Equal(1, last.Depth);
    }

    [Fact]
    public void Build_OfZeroSizeRootHasNoArcsAndSpansHaveNoSweep()
    {
        var root = SunburstTestTree.Root(@"X:\empty", SunburstTestTree.File("empty.bin", 0));

        var layout = SunburstLayout.Build(root, MaxRingsForEdgeCases);
        var span = Assert.NotNull(SunburstLayout.FindSpan(root, SunburstTestTree.Find(root, "empty.bin")));

        Assert.Empty(layout.Arcs);
        Assert.Equal(0.0, span.SweepAngle);
    }

    [Fact]
    public void Build_GivesZeroSizeCloudChildrenNoArcAndNoMergedArc()
    {
        var root = SunburstTestTree.Root(
            @"X:\cloud",
            SunburstTestTree.File("local.bin", BigSize),
            SunburstTestTree.CloudFile("online-only.docx"));

        var layout = SunburstLayout.Build(root, MaxRingsForEdgeCases);

        var arc = Assert.Single(layout.Arcs);
        Assert.Same(SunburstTestTree.Find(root, "local.bin"), arc.Node);
        Assert.Equal(SunburstLayout.FullCircle, arc.SweepAngle, Precision);
        Assert.Null(layout.FindArc(SunburstTestTree.Find(root, "online-only.docx")));
    }

    [Theory]
    [InlineData(-0.1, 359.9)]
    [InlineData(360.0, 0.0)]
    [InlineData(720.5, 0.5)]
    [InlineData(90.0, 90.0)]
    public void NormalizeAngle_WrapsIntoZeroToFullCircle(double angle, double expected)
    {
        Assert.Equal(expected, SunburstLayout.NormalizeAngle(angle), Precision);
    }

    private static void AssertArc(SunburstArc arc, FileNode expectedNode, double expectedStart, double expectedSweep)
    {
        Assert.Same(expectedNode, arc.Node);
        Assert.Equal(expectedStart, arc.StartAngle, Precision);
        Assert.Equal(expectedSweep, arc.SweepAngle, Precision);
    }

    /// <summary>root -> {folder -> {large, medium}, smallFile, tiny1, tiny2}.</summary>
    private sealed record TestTree(FileNode Root, FileNode Folder, FileNode Large, FileNode Medium, FileNode SmallFile)
    {
        public static TestTree Create()
        {
            var root = FileNode.CreateRoot(@"X:\root", modified);
            var folder = FileNode.CreateDirectory("folder", modified);
            var large = FileNode.CreateFile("large.bin", LargeSize, modified);
            var medium = FileNode.CreateFile("medium.bin", MediumSize, modified);
            var smallFile = FileNode.CreateFile("small.bin", SmallFileSize, modified);
            root.AddChildUnordered(folder);
            root.AddChildUnordered(smallFile);
            root.AddChildUnordered(FileNode.CreateFile("tiny1.bin", TinySize, modified));
            root.AddChildUnordered(FileNode.CreateFile("tiny2.bin", TinySize, modified));
            folder.AddChildUnordered(medium);
            folder.AddChildUnordered(large);
            root.AggregateSubtree();
            return new TestTree(root, folder, large, medium, smallFile);
        }
    }
}
