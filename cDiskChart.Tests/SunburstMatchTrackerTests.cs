using cDiskChart.Controls;
using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class SunburstMatchTrackerTests
{
    private const int SliceSize = 2;
    private const int SingleNode = 1;
    private const long ClipSize = 500;
    private const long SongSize = 300;
    private const long NotesSize = 100;

    [Theory]
    [InlineData(FileCategory.Video, null, FileCategory.Audio, null)]
    [InlineData(null, "a", null, "ab")]
    public void Refresh_BackToAdoptedCriteriaCancelsTheInterimWalk(FileCategory? firstCategory, string? firstSearch, FileCategory? secondCategory, string? secondSearch)
    {
        var root = CreateTree();
        var first = new SunburstFilter(firstCategory, firstSearch);
        var second = new SunburstFilter(secondCategory, secondSearch);
        var tracker = new SunburstMatchTracker();
        var firstWalk = AdoptWalk(tracker, first, root);

        var secondWalk = tracker.Refresh(second, root);
        var backToFirst = tracker.Refresh(first, root);

        Assert.NotNull(secondWalk);
        Assert.Null(backToFirst);
        Assert.Null(tracker.Walk);
        Assert.Equal(SunburstMatchProgress.Cancelled, tracker.Advance(secondWalk, int.MaxValue, first, root));
        Assert.Same(firstWalk, tracker.Usable(first, root));
        Assert.Same(firstWalk, tracker.ForStyling(first, root));
    }

    [Fact]
    public void Refresh_BackToOldRootNeverAdoptsTheWalkStartedForAnUnrelatedRoot()
    {
        var root = CreateTree();
        var unrelated = CreateTree();
        var filter = new SunburstFilter(FileCategory.Video, null);
        var tracker = new SunburstMatchTracker();
        var adopted = AdoptWalk(tracker, filter, root);

        var abandoned = tracker.Refresh(filter, unrelated);
        var backToOld = tracker.Refresh(filter, root);

        Assert.NotNull(abandoned);
        Assert.Null(backToOld);
        Assert.Equal(SunburstMatchProgress.Cancelled, tracker.Advance(abandoned, int.MaxValue, filter, unrelated));
        Assert.Same(adopted, tracker.Usable(filter, root));
    }

    [Fact]
    public void ForStyling_UsesThePartialWalkForANewRootSoOnlyProvenMatchesStayLit()
    {
        var root = CreateTree();
        var media = SunburstTestTree.Find(root, "media");
        var filter = new SunburstFilter(FileCategory.Video, null);
        var tracker = new SunburstMatchTracker();
        AdoptWalk(tracker, filter, media);

        var partial = tracker.Refresh(filter, root);
        Assert.NotNull(partial);
        Assert.Equal(SunburstMatchProgress.Pending, tracker.Advance(partial, SingleNode, filter, root));

        Assert.Same(partial, tracker.ForStyling(filter, root));
        Assert.False(partial.SubtreeMatches(media));
    }

    private static SunburstMatchIndex AdoptWalk(SunburstMatchTracker tracker, SunburstFilter filter, FileNode root)
    {
        var walk = tracker.Refresh(filter, root);
        Assert.NotNull(walk);
        var progress = SunburstMatchProgress.Pending;
        while (progress == SunburstMatchProgress.Pending)
        {
            progress = tracker.Advance(walk, SliceSize, filter, root);
        }

        Assert.Equal(SunburstMatchProgress.Adopted, progress);
        return walk;
    }

    /// <summary>X:\m{media{clip.mp4, song.mp3}, notes.txt}.</summary>
    private static FileNode CreateTree()
    {
        return SunburstTestTree.Root(
            @"X:\m",
            SunburstTestTree.Dir(
                "media",
                SunburstTestTree.File("clip.mp4", ClipSize),
                SunburstTestTree.File("song.mp3", SongSize)),
            SunburstTestTree.File("notes.txt", NotesSize));
    }
}
