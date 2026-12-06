using cDiskChart.Controls;
using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class SunburstCategoryCacheTests
{
    private const long Megabyte = 1024 * 1024;
    private const long IsoSize = 900 * Megabyte;
    private const long LauncherSize = 50 * Megabyte;
    private const long ReportSize = 600 * Megabyte;
    private const long PhotoSize = 100 * Megabyte;
    private const int DirectChildrenOnly = 1;
    private const int TwoLevels = 2;
    private const int GamesBudget = 5;
    private const int DriveBudget = 6;

    [Fact]
    public void GetDominant_WithBudgetOneCountsDeeperDirectoriesAsFolderThatNeverOutvotes()
    {
        var users = SunburstTestTree.Find(CreateDrive(), "Users");
        var cache = new SunburstCategoryCache();

        Assert.Equal(FileCategory.Images, cache.GetDominant(users, DirectChildrenOnly));
        Assert.Equal(FileCategory.Documents, cache.GetDominant(users, TwoLevels));
    }

    [Fact]
    public void GetDominant_ReturnsFolderOnlyWhenNoFileBytesWereSeen()
    {
        var root = SunburstTestTree.Root(
            @"X:\nest",
            SunburstTestTree.Dir("outer", SunburstTestTree.Dir("inner", SunburstTestTree.File("clip.mp4", PhotoSize))));
        var outer = SunburstTestTree.Find(root, "outer");
        var cache = new SunburstCategoryCache();

        Assert.Equal(FileCategory.Folder, cache.GetDominant(outer, DirectChildrenOnly));
        Assert.Equal(FileCategory.Video, cache.GetDominant(outer, TwoLevels));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetDominant_ReflectsDetachOfLargestFileWithOrWithoutInvalidate(bool invalidate)
    {
        var drive = CreateDrive();
        var games = SunburstTestTree.Find(drive, "Games");
        var cache = new SunburstCategoryCache();
        Assert.Equal(FileCategory.Archives, cache.GetDominant(games, GamesBudget));
        Assert.Equal(FileCategory.Archives, cache.GetDominant(drive, DriveBudget));

        SunburstTestTree.Find(games, "big.iso").Detach();
        if (invalidate)
        {
            cache.Invalidate(games);
        }

        Assert.Equal(FileCategory.Applications, cache.GetDominant(games, GamesBudget));
        Assert.Equal(FileCategory.Documents, cache.GetDominant(drive, DriveBudget));
    }

    [Fact]
    public void Invalidate_DropsChangedNodeAndEveryAncestorEvenWhenTotalsAreUnchanged()
    {
        var drive = CreateDrive();
        var games = SunburstTestTree.Find(drive, "Games");
        var cache = new SunburstCategoryCache();
        Assert.Equal(FileCategory.Archives, cache.GetDominant(drive, DriveBudget));

        // Swapping in a same-size file keeps Size and FileCount, so only Invalidate can reveal the change.
        SunburstTestTree.Find(games, "big.iso").Detach();
        games.AddChild(SunburstTestTree.File("big.mp4", IsoSize));
        cache.Invalidate(games);

        Assert.Equal(FileCategory.Video, cache.GetDominant(games, GamesBudget));
        Assert.Equal(FileCategory.Video, cache.GetDominant(drive, DriveBudget));
    }

    /// <summary>X:\{Games{big.iso, launcher.exe}, Users{docs{report.docx}, photo.jpg}}.</summary>
    private static FileNode CreateDrive()
    {
        return SunburstTestTree.Root(
            @"X:\",
            SunburstTestTree.Dir(
                "Games",
                SunburstTestTree.File("big.iso", IsoSize),
                SunburstTestTree.File("launcher.exe", LauncherSize)),
            SunburstTestTree.Dir(
                "Users",
                SunburstTestTree.Dir("docs", SunburstTestTree.File("report.docx", ReportSize)),
                SunburstTestTree.File("photo.jpg", PhotoSize)));
    }
}
