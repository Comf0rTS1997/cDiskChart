using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsStoreTests
{
    private const string RootPath = @"X:\Data";

    private readonly DateTimeOffset scannedAt = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(@"X:\Data")]
    [InlineData(@"x:\data")]
    [InlineData(@"X:\DATA\")]
    public void Find_IgnoresCaseAndTrailingSeparator(string lookup)
    {
        var store = new ResultsStore();
        var results = CreateResults();

        store.Keep(new ResultsStoreEntry(results, null, scannedAt));

        Assert.Same(results, store.Find(lookup)!.Results);
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData(@"C:", true)]
    [InlineData(@"c:\data", false)]
    [InlineData(@"c:\data\", false)]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\server\share\", true)]
    [InlineData(@"\\server\share\dir", false)]
    [InlineData(@"data", false)]
    public void IsDriveRoot_IsTrueOnlyForAVolumeRoot(string path, bool expected)
    {
        Assert.Equal(expected, ResultsStore.IsDriveRoot(path));
    }

    [Fact]
    public void Keep_ForTheSameRoot_ReplacesTheEntryInPlace()
    {
        var store = new ResultsStore();
        var later = scannedAt.AddMinutes(5);
        store.Keep(new ResultsStoreEntry(CreateResults(), null, scannedAt));
        var replacement = CreateResults();

        store.Keep(new ResultsStoreEntry(replacement, null, later));

        var entry = Assert.Single(store.Entries);
        Assert.Same(replacement, entry.Results);
        Assert.Equal(later, entry.ScannedAt);
    }

    [Fact]
    public void Find_OfAnUnknownRoot_ReturnsNull()
    {
        Assert.Null(new ResultsStore().Find(RootPath));
    }

    [Fact]
    public void Keep_ForTheSameRoot_DisposesTheReplacedResult()
    {
        var store = new ResultsStore();
        var replaced = CreateResults();
        store.Keep(new ResultsStoreEntry(replaced, null, scannedAt));
        var replacement = CreateResults();

        store.Keep(new ResultsStoreEntry(replacement, null, scannedAt));

        Assert.True(replaced.IsDisposed);
        Assert.False(replacement.IsDisposed);
    }

    [Fact]
    public void Keep_BeyondTheCap_EvictsAndDisposesTheLeastRecentlyOpened()
    {
        var store = new ResultsStore();
        var kept = Enumerable.Range(0, ResultsStore.Capacity + 1).Select(index => CreateResults(RootPath + index)).ToList();

        foreach (var results in kept)
        {
            store.Keep(new ResultsStoreEntry(results, null, scannedAt));
        }

        Assert.True(kept[0].IsDisposed);
        Assert.Null(store.Find(RootPath + 0));
        Assert.Equal(kept.Skip(1), store.Entries.Select(entry => entry.Results));
        Assert.All(kept.Skip(1), results => Assert.False(results.IsDisposed));
    }

    [Fact]
    public void MarkOpened_MakesAReopenedResultTheLastToBeEvicted()
    {
        var store = new ResultsStore();
        var kept = Enumerable.Range(0, ResultsStore.Capacity).Select(index => CreateResults(RootPath + index)).ToList();
        foreach (var results in kept)
        {
            store.Keep(new ResultsStoreEntry(results, null, scannedAt));
        }

        store.MarkOpened(kept[0]);
        store.Keep(new ResultsStoreEntry(CreateResults(RootPath + ResultsStore.Capacity), null, scannedAt));

        Assert.False(kept[0].IsDisposed);
        Assert.True(kept[1].IsDisposed);
        Assert.Null(store.Find(RootPath + 1));
    }

    [Fact]
    public void Clear_DisposesAndForgetsEveryKeptResult()
    {
        var store = new ResultsStore();
        var kept = Enumerable.Range(0, ResultsStore.Capacity).Select(index => CreateResults(RootPath + index)).ToList();
        foreach (var results in kept)
        {
            store.Keep(new ResultsStoreEntry(results, null, scannedAt));
        }

        store.Clear();

        Assert.All(kept, results => Assert.True(results.IsDisposed));
        Assert.Empty(store.Entries);
        Assert.Null(store.Find(RootPath + 0));
    }

    [Fact]
    public void Keep_AfterClear_StartsAFreshLeastRecentlyOpenedOrder()
    {
        var store = new ResultsStore();
        store.Keep(new ResultsStoreEntry(CreateResults(RootPath + 0), null, scannedAt));
        store.Clear();
        var kept = Enumerable.Range(1, ResultsStore.Capacity).Select(index => CreateResults(RootPath + index)).ToList();

        foreach (var results in kept)
        {
            store.Keep(new ResultsStoreEntry(results, null, scannedAt));
        }

        Assert.Equal(kept, store.Entries.Select(entry => entry.Results));
        Assert.All(kept, results => Assert.False(results.IsDisposed));
    }

    [Fact]
    public void Keep_ForTheSameRoot_DisposesTheReplacedUsageAndGrowth()
    {
        var store = new ResultsStore();
        var replaced = CreateEntry(RootPath);
        store.Keep(replaced);
        var replacement = CreateEntry(RootPath);

        store.Keep(replacement);

        Assert.True(replaced.Results.IsDisposed);
        Assert.True(replaced.Growth!.IsDisposed);
        Assert.False(replacement.Results.IsDisposed);
        Assert.False(replacement.Growth!.IsDisposed);
        Assert.Same(replacement, store.Find(RootPath));
    }

    [Fact]
    public void Keep_TheSameViewModelsAgain_DisposesNeither()
    {
        var store = new ResultsStore();
        var entry = CreateEntry(RootPath);
        store.Keep(entry);

        store.Keep(entry with { ScannedAt = scannedAt.AddMinutes(1) });

        Assert.False(entry.Results.IsDisposed);
        Assert.False(entry.Growth!.IsDisposed);
    }

    [Fact]
    public void Keep_BeyondTheCap_EvictsAndDisposesUsageAndGrowth()
    {
        var store = new ResultsStore();
        var kept = Enumerable.Range(0, ResultsStore.Capacity + 1).Select(index => CreateEntry(RootPath + index)).ToList();

        foreach (var entry in kept)
        {
            store.Keep(entry);
        }

        Assert.True(kept[0].Results.IsDisposed);
        Assert.True(kept[0].Growth!.IsDisposed);
        Assert.All(kept.Skip(1), entry => Assert.False(entry.Growth!.IsDisposed));
    }

    [Fact]
    public void Clear_DisposesUsageAndGrowthOfEveryEntry()
    {
        var store = new ResultsStore();
        var kept = Enumerable.Range(0, ResultsStore.Capacity).Select(index => CreateEntry(RootPath + index)).ToList();
        foreach (var entry in kept)
        {
            store.Keep(entry);
        }

        store.Clear();

        Assert.All(kept, entry => Assert.True(entry.Results.IsDisposed));
        Assert.All(kept, entry => Assert.True(entry.Growth!.IsDisposed));
    }

    private ResultsStoreEntry CreateEntry(string rootPath)
    {
        return new ResultsStoreEntry(CreateResults(rootPath), CreateGrowth(rootPath), scannedAt);
    }

    private static ResultsViewModel CreateResults()
    {
        return CreateResults(RootPath);
    }

    private static ResultsViewModel CreateResults(string rootPath)
    {
        var root = ViewModelTestMain.CreateTree(rootPath);
        return ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs()).Results;
    }

    private ResultsViewModel CreateGrowth(string rootPath)
    {
        var root = ViewModelTestHistory.CreateGrowthTree(rootPath);
        var dialogs = new ViewModelTestDialogs();
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs);
        var services = ViewModelTestTree.CreateServices(fileActions, dialogs, new ViewModelTestDialogHost());
        return new ResultsViewModel(root, ResultsTreeSummary.Compute(root), TimeSpan.Zero, deleter, services, new ResultsGrowthInfo(scannedAt.AddDays(-1)));
    }
}
