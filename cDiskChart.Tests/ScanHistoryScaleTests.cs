using System.Diagnostics;
using cDiskChart.History;
using cDiskChart.Models;
using Xunit.Abstractions;
using Tree = cDiskChart.Tests.SunburstTestTree;

namespace cDiskChart.Tests;

public sealed class ScanHistoryScaleTests
{
    private const string RootPath = @"X:\data";
    private const int DeepLevels = 10_000;
    private const int LargeFolders = 1_000;
    private const int LargeFilesPerFolder = 300;
    private const int GrowEvery = 1_000;
    private const long GrownBytes = 4_096;
    private static readonly DateTimeOffset firstScan = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset secondScan = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    // Generous so a loaded build machine never flakes; the measured times are logged below.
    private static readonly TimeSpan largeTreeBudget = TimeSpan.FromSeconds(15);

    private readonly ITestOutputHelper output;

    public ScanHistoryScaleTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void CompareAndSave_HandlesTenThousandLevelsWithoutOverflow()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(ScanHistoryTestTree.Deep(RootPath, DeepLevels, Tree.File("leaf.bin", 10)), firstScan, CancellationToken.None);

        var diff = store.CompareAndSave(
            ScanHistoryTestTree.Deep(RootPath, DeepLevels, Tree.File("leaf.bin", 25), Tree.File("new.bin", 7)),
            secondScan,
            CancellationToken.None);

        Assert.NotNull(diff);
        Assert.Equal(22, diff.Root.Size);
        var node = diff.Root;
        for (var level = 0; level < DeepLevels; level++)
        {
            node = ScanHistoryTestTree.SingleChild(node);
            Assert.Equal("d" + level, node.Name);
            Assert.Equal(22, node.Size);
        }

        Assert.Equal(new[] { 15L, 7L }, node.Children.Select(child => child.Size));
    }

    [Fact]
    public void CompareAndSave_DiffsThreeHundredThousandFilesQuickly()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var before = ScanHistoryTestTree.Wide(RootPath, LargeFolders, LargeFilesPerFolder, SizeOf);
        var after = ScanHistoryTestTree.Wide(RootPath, LargeFolders, LargeFilesPerFolder, (folder, file) => SizeOf(folder, file) + GrowthOf(folder, file));

        var firstTime = Stopwatch.StartNew();
        store.CompareAndSave(before, firstScan, CancellationToken.None);
        firstTime.Stop();
        var snapshotBytes = new FileInfo(Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension))).Length;
        var secondTime = Stopwatch.StartNew();
        var diff = store.CompareAndSave(after, secondScan, CancellationToken.None);
        secondTime.Stop();

        output.WriteLine($"{LargeFolders * LargeFilesPerFolder} files: save {firstTime.ElapsedMilliseconds} ms, compare and save {secondTime.ElapsedMilliseconds} ms, snapshot {snapshotBytes} bytes");
        Assert.NotNull(diff);
        var grownFiles = LargeFolders * LargeFilesPerFolder / GrowEvery;
        Assert.Equal(grownFiles, diff.Root.FileCount);
        Assert.Equal(grownFiles * GrownBytes, diff.Root.Size);
        Assert.InRange(firstTime.Elapsed + secondTime.Elapsed, TimeSpan.Zero, largeTreeBudget);
    }

    private static long SizeOf(int folder, int file)
    {
        return (folder * 7919L) + file;
    }

    private static long GrowthOf(int folder, int file)
    {
        return ((folder * LargeFilesPerFolder) + file) % GrowEvery == 0 ? GrownBytes : 0;
    }
}
