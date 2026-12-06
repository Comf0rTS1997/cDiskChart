using cDiskChart.Models;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

/// <summary>Deleting a link's owner moves its bytes to a survivor, which cached legend totals must follow.</summary>
public sealed class ResultsViewModelHardLinkTests
{
    private const int LinkedLength = 4000;
    private const string TargetPath = @"b\target.bin";
    private const string OwnerPath = @"a\link.bin";
    private const string LastPath = @"c\link.bin";
    private const string SurvivorFolder = "b";

    [ScanHardLinkFact]
    public async Task Delete_OfHardLinkOwner_KeepsLegendTotalsEqualToTheTree()
    {
        using var directory = CreateLinkedTree();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var owner = ViewModelTestTree.Find(root, OwnerPath);
        var survivorParent = ViewModelTestTree.Find(root, SurvivorFolder);
        Assert.False(owner.IsHardLinkDuplicate);
        results.NavigateToCommand.Execute(survivorParent);
        await results.LegendTask;
        results.NavigateUpCommand.Execute(null);

        await deleter.DeleteAsync(new[] { owner });
        await results.LegendTask;

        Assert.False(ViewModelTestTree.Find(root, TargetPath).IsHardLinkDuplicate);
        Assert.Equal(TreeTotals(root), LegendTotals(results));
        results.NavigateToCommand.Execute(survivorParent);
        await results.LegendTask;
        Assert.Equal(TreeTotals(survivorParent), LegendTotals(results));
    }

    private static Dictionary<FileCategory, long> TreeTotals(FileNode folder)
    {
        return ResultsTreeQueries.SumByCategory(folder, CancellationToken.None)!
            .Where(pair => pair.Value > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    private static Dictionary<FileCategory, long> LegendTotals(ResultsViewModel results)
    {
        return results.Legend.Where(chip => chip.Total > 0).ToDictionary(chip => chip.Category, chip => chip.Total);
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
}
