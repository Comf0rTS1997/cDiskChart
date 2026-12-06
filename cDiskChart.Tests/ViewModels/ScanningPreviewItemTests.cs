using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ScanningPreviewItemTests
{
    private const long RootFileBytes = 100;

    [Fact]
    public void ListLargest_ListsFoldersLargestFirstWithTheirShareOfTheScannedTotal()
    {
        var snapshot = ScanningPreviewTestSnapshot.Create(RootFileBytes, 300, 600);

        var items = ScanningPreviewItem.ListLargest(snapshot);

        Assert.Equal(
            new[]
            {
                new ScanningPreviewItem(ScanningPreviewTestSnapshot.FolderName(1), SizeFormatter.Format(600), 0.6),
                new ScanningPreviewItem(ScanningPreviewTestSnapshot.FolderName(0), SizeFormatter.Format(300), 0.3),
            },
            items);
    }

    [Fact]
    public void ListLargest_KeepsOnlyTheBiggestFolders()
    {
        var sizes = Enumerable.Range(1, ScanningPreviewItem.MaxCount + 4).Select(size => (long)size).ToArray();

        var items = ScanningPreviewItem.ListLargest(ScanningPreviewTestSnapshot.Create(0, sizes));

        Assert.Equal(ScanningPreviewItem.MaxCount, items.Count);
        Assert.Equal(ScanningPreviewTestSnapshot.FolderName(sizes.Length - 1), items[0].Name);
        Assert.Equal(items.OrderByDescending(item => item.Fraction), items);
    }

    [Fact]
    public void ListLargest_OfAnEmptyScan_HasZeroShares()
    {
        var items = ScanningPreviewItem.ListLargest(ScanningPreviewTestSnapshot.Create(0, 0, 0));

        Assert.All(items, item => Assert.Equal(0.0, item.Fraction));
    }
}
