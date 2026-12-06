using System.Diagnostics;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanSyntheticTreeTests
{
    private const string RootLabel = @"X:\synthetic";
    private const int Directories = 50;
    private const int FilesPerDirectory = 3;
    private const int Subdirectories = 4;
    private const long RequestedNodes = 10_000;
    private const int SlowDirectories = 100_000;
    private const int CancelAfterMilliseconds = 50;
    private static readonly TimeSpan slowDirectoryDelay = TimeSpan.FromMilliseconds(5);

    // Generous so a busy test machine cannot flake; the scan normally stops within a few milliseconds.
    private static readonly TimeSpan maxCancelLatency = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task ScanAsync_BuildsExactlyTheRequestedShapeWithoutTouchingDisk()
    {
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, Subdirectories, TimeSpan.Zero);
        var progress = new ScanRecordingProgress();
        using var pause = new ScanPauseGate();

        var root = await new ScanSyntheticTree(shape).ScanAsync(RootLabel, progress, pause, CancellationToken.None);

        var nodes = SunburstTestTree.SelfAndDescendants(root).ToList();
        Assert.Equal(shape.NodeCount, nodes.Count);
        Assert.Equal(Directories, nodes.Count(node => node.IsDirectory));
        Assert.Equal(Directories * FilesPerDirectory, root.FileCount);
        Assert.Equal(nodes.Where(node => !node.IsDirectory).Sum(node => node.Size), root.Size);
        Assert.Equal(RootLabel, root.FullPath);
        Assert.Contains(nodes, node => node.Category == FileCategory.Video);
        Assert.All(nodes, node => Assert.Equal(node.Children.OrderByDescending(child => child.Size), node.Children));
        var last = Assert.IsType<ScanProgress>(progress.Last);
        Assert.Equal(Directories, last.DirectoriesFound);
        Assert.Equal(Directories, last.DirectoriesDone);
        Assert.Equal(root.FileCount, last.Files);
        Assert.Equal(root.Size, last.Bytes);
    }

    [Fact]
    public void ForNodeCount_CoversAtLeastTheRequestedNodes()
    {
        var shape = ScanSyntheticShape.ForNodeCount(RequestedNodes);

        Assert.InRange(shape.NodeCount, RequestedNodes, RequestedNodes + shape.FilesPerDirectory);
        Assert.Equal(TimeSpan.Zero, shape.DelayPerDirectory);
    }

    [Fact]
    public async Task ScanAsync_StopsPromptlyWhenCanceledMidScan()
    {
        var shape = new ScanSyntheticShape(SlowDirectories, FilesPerDirectory, Subdirectories, slowDirectoryDelay);
        using var cancellation = new CancellationTokenSource();
        using var pause = new ScanPauseGate();
        var scan = new ScanSyntheticTree(shape).ScanAsync(RootLabel, new ScanRecordingProgress(), pause, cancellation.Token);
        await Task.Delay(CancelAfterMilliseconds);
        var stopwatch = Stopwatch.StartNew();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
        Assert.True(stopwatch.Elapsed < maxCancelLatency, $"Scan took {stopwatch.Elapsed} to stop after cancellation.");
    }
}
