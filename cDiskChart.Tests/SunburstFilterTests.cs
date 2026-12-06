using cDiskChart.Controls;
using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class SunburstFilterTests
{
    private const int TwoRings = 2;
    private const int SliceSize = 3;
    private const long ClipSize = 500;
    private const long NotesSize = 100;
    private const long DocumentSize = 300;
    private const long BigSize = 10000;
    private const long TinySize = 1;

    [Fact]
    public void IsDimmed_KeepsDirectoryLitWhenMatchIsBelowMaxRings()
    {
        var root = CreateMediaTree();
        var layout = SunburstLayout.Build(root, TwoRings);
        var filter = new SunburstFilter(FileCategory.Video, null);
        var matches = SunburstMatchIndex.Build(root, filter);

        Assert.False(filter.IsDimmed(ArcOf(layout, root, "media"), matches, layout));
        Assert.False(filter.IsDimmed(ArcOf(layout, root, @"media\deep"), matches, layout));
        Assert.True(filter.IsDimmed(ArcOf(layout, root, @"media\notes.txt"), matches, layout));
        Assert.True(filter.IsDimmed(ArcOf(layout, root, "docs"), matches, layout));
        Assert.Null(layout.FindArc(SunburstTestTree.Find(root, @"media\deep\deeper")));
    }

    [Theory]
    [InlineData("big.txt", "small.mp4", false)]
    [InlineData("big.mp4", "small.txt", true)]
    public void IsDimmed_LightsMergedArcOnlyWhenAMergedChildMatches(string bigName, string smallName, bool expectedDimmed)
    {
        var root = SunburstTestTree.Root(@"X:\merged", SunburstTestTree.File(bigName, BigSize), SunburstTestTree.File(smallName, TinySize));
        var layout = SunburstLayout.Build(root, TwoRings);
        var filter = new SunburstFilter(FileCategory.Video, null);
        var merged = Assert.Single(layout.Arcs, arc => arc.IsMerged);

        Assert.Equal(expectedDimmed, filter.IsDimmed(merged, SunburstMatchIndex.Build(root, filter), layout));
    }

    [Fact]
    public void IsDimmed_IsNeverTrueForAnInactiveFilter()
    {
        var root = CreateMediaTree();
        var layout = SunburstLayout.Build(root, TwoRings);
        var filter = new SunburstFilter(null, "   ");

        Assert.False(filter.IsActive);
        Assert.All(layout.Arcs, arc => Assert.False(filter.IsDimmed(arc, SunburstMatchIndex.Build(root, filter), layout)));
    }

    [Theory]
    [InlineData(FileCategory.Video, null, FileCategory.Video, true)]
    [InlineData(FileCategory.Video, null, FileCategory.Audio, false)]
    [InlineData(null, "med", FileCategory.Video, false)]
    [InlineData(FileCategory.Video, "MED", FileCategory.Video, true)]
    [InlineData(FileCategory.Video, "xyz", FileCategory.Video, false)]
    public void MatchesDominant_RequiresCategoryEqualToDominantAndMatchingName(FileCategory? category, string? search, FileCategory dominant, bool expected)
    {
        var media = SunburstTestTree.Find(CreateMediaTree(), "media");

        Assert.Equal(expected, new SunburstFilter(category, search).MatchesDominant(media, dominant));
    }

    [Fact]
    public void Search_IsCaseInsensitiveContainsOnName()
    {
        var root = CreateMediaTree();
        var filter = new SunburstFilter(null, "CLIP");
        var matches = SunburstMatchIndex.Build(root, filter);

        Assert.True(filter.Matches(SunburstTestTree.Find(root, @"media\deep\deeper\clip.mp4")));
        Assert.False(filter.Matches(SunburstTestTree.Find(root, @"media\notes.txt")));
        Assert.True(matches.SubtreeMatches(SunburstTestTree.Find(root, "media")));
        Assert.False(matches.SubtreeMatches(SunburstTestTree.Find(root, "docs")));
    }

    [Fact]
    public void Advance_InSlicesMarksTheSameDirectoriesAsBuild()
    {
        var root = CreateMediaTree();
        var filter = new SunburstFilter(FileCategory.Video, null);
        var sliced = new SunburstMatchIndex(root, filter);
        var slices = 1;
        while (!sliced.Advance(SliceSize))
        {
            slices++;
        }

        var built = SunburstMatchIndex.Build(root, filter);

        Assert.True(slices > 1);
        Assert.All(SunburstTestTree.SelfAndDescendants(root), node => Assert.Equal(built.SubtreeMatches(node), sliced.SubtreeMatches(node)));
    }

    private static SunburstArc ArcOf(SunburstLayout layout, FileNode root, string relativePath)
    {
        return Assert.IsType<SunburstArc>(layout.FindArc(SunburstTestTree.Find(root, relativePath)));
    }

    /// <summary>X:\r{media{deep{deeper{clip.mp4}}, notes.txt}, docs{a.txt}}.</summary>
    private static FileNode CreateMediaTree()
    {
        return SunburstTestTree.Root(
            @"X:\r",
            SunburstTestTree.Dir(
                "media",
                SunburstTestTree.Dir("deep", SunburstTestTree.Dir("deeper", SunburstTestTree.File("clip.mp4", ClipSize))),
                SunburstTestTree.File("notes.txt", NotesSize)),
            SunburstTestTree.Dir("docs", SunburstTestTree.File("a.txt", DocumentSize)));
    }
}
