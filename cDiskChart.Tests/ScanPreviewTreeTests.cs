using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanPreviewTreeTests : IDisposable
{
    private const string RootPath = @"X:\preview";
    private const int Directories = 300;
    private const int TopLevelFolders = 12;

    // Above CounterFlushThreshold, so every directory also flushes into the preview mid-way.
    private const int FilesPerDirectory = 1500;
    private const int PauseAfterReads = 40;
    private const int SlowDirectories = 60;
    private const int SlowFilesPerDirectory = 3;
    private const int SlowSubdirectories = 3;

    private static readonly TimeSpan slowDirectoryDelay = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan settleTime = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan pausedWatch = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    private readonly ScanPauseGate pause = new();

    public void Dispose()
    {
        pause.Dispose();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(16)]
    public async Task Snapshot_AfterTheWalk_MatchesTheTreeDownToPreviewDepth(int workerCount)
    {
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, TopLevelFolders, TimeSpan.Zero);
        using var session = CreateSession(shape, new PreviewRecordingProgress(), workerCount, int.MaxValue);

        var root = await session.RunAsync().WaitAsync(hangLimit);
        var snapshot = session.Preview.Snapshot();

        Assert.Equal(root.Size, snapshot.Size);
        Assert.Equal(root.FileCount, snapshot.FileCount);
        Assert.Equal(RootPath, snapshot.FullPath);
        var folders = root.Children.Where(child => child.IsDirectory).ToList();
        Assert.Equal(TopLevelFolders, snapshot.Children.Count);
        Assert.Equal(snapshot.Children.OrderByDescending(child => child.Size), snapshot.Children);
        Assert.All(snapshot.Children, child => Assert.Empty(child.Children));
        foreach (var folder in folders)
        {
            var previewFolder = Assert.Single(snapshot.Children, child => child.Name == folder.Name);
            Assert.Equal(folder.Size, previewFolder.Size);
            Assert.Equal(folder.FileCount, previewFolder.FileCount);
            Assert.Equal(folder.FullPath, previewFolder.FullPath);
        }
    }

    [Fact]
    public async Task Snapshot_TakenMidWalk_IsItsOwnTreeAndTheWalkNeverChangesIt()
    {
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, TopLevelFolders, TimeSpan.Zero);
        using var session = CreateSession(shape, new PreviewRecordingProgress(), 1, PauseAfterReads);

        var run = session.RunAsync();
        await WaitUntilPausedAsync();
        var midWalk = session.Preview.Snapshot();
        var midSizes = Totals(midWalk);
        pause.Resume();
        var root = await run.WaitAsync(hangLimit);

        var liveNodes = new HashSet<FileNode>(SunburstTestTree.SelfAndDescendants(root), ReferenceEqualityComparer.Instance);
        Assert.DoesNotContain(midWalk, liveNodes);
        Assert.All(midWalk.Children, child => Assert.DoesNotContain(child, liveNodes));
        Assert.Equal(midSizes, Totals(midWalk));
        Assert.InRange(midWalk.Size, 1, root.Size - 1);
        Assert.NotSame(midWalk, session.Preview.Snapshot());
    }

    [Fact]
    public async Task Progress_DeliversSnapshotsWhileWalking_AndNoneOnceTheWalkEnds()
    {
        var shape = new ScanSyntheticShape(SlowDirectories, SlowFilesPerDirectory, SlowSubdirectories, slowDirectoryDelay);
        var progress = new PreviewRecordingProgress();
        using var session = CreateSession(shape, progress, 1, int.MaxValue);

        var root = await session.RunAsync().WaitAsync(hangLimit);
        var reportsAtEnd = progress.Reports.Count;
        var previews = progress.Reports.Select(report => report.Preview).OfType<FileNode>().ToList();
        await Task.Delay(settleTime);

        Assert.NotEmpty(previews);
        Assert.Equal(previews.Count, previews.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.All(previews, preview => Assert.InRange(preview.Size, 0, root.Size));
        Assert.Null(progress.Reports[^1].Preview);
        Assert.Equal(root.FileCount, progress.Reports[^1].Files);
        Assert.Equal(reportsAtEnd, progress.Reports.Count);
    }

    [Fact]
    public async Task Progress_WhileNothingChanges_BuildsNoNewSnapshots()
    {
        var shape = new ScanSyntheticShape(Directories, SlowFilesPerDirectory, TopLevelFolders, TimeSpan.Zero);
        var progress = new PreviewRecordingProgress();
        using var session = CreateSession(shape, progress, 1, int.MaxValue);
        pause.Pause();

        var run = session.RunAsync();
        await Task.Delay(pausedWatch);
        var previewsWhilePaused = progress.Reports.Count(report => report.Preview is not null);
        pause.Resume();
        await run.WaitAsync(hangLimit);

        Assert.InRange(previewsWhilePaused, 0, 1);
    }

    private ScanSession CreateSession(ScanSyntheticShape shape, PreviewRecordingProgress progress, int workerCount, int pauseAfterReads)
    {
        var budget = new ScanSyntheticBudget(shape.DirectoryCount - 1L);
        var reads = new PausingReads(pause, pauseAfterReads);
        var root = FileNode.CreateRoot(RootPath, ScanSyntheticSource.BaseTime);
        return new ScanSession(root, progress, pause, CancellationToken.None, () => new PausingSource(new ScanSyntheticSource(shape, budget), reads), null, workerCount);
    }

    // The single worker pauses inside a read and then blocks at its next checkpoint, so the counters hold still.
    private async Task WaitUntilPausedAsync()
    {
        var deadline = DateTime.UtcNow + hangLimit;
        while (!pause.IsPaused)
        {
            Assert.True(DateTime.UtcNow < deadline, "The walk never paused.");
            await Task.Delay(settleTime);
        }

        await Task.Delay(settleTime);
    }

    private static List<(string Name, long Size, long FileCount)> Totals(FileNode snapshot)
    {
        return SunburstTestTree.SelfAndDescendants(snapshot).Select(node => (node.Name, node.Size, node.FileCount)).ToList();
    }

    /// <summary>Keeps every report, since previews ride on only some of them.</summary>
    private sealed class PreviewRecordingProgress : IProgress<ScanProgress>
    {
        private readonly object gate = new();
        private readonly List<ScanProgress> reports = new();

        public IReadOnlyList<ScanProgress> Reports
        {
            get
            {
                lock (gate)
                {
                    return reports.ToList();
                }
            }
        }

        public void Report(ScanProgress value)
        {
            lock (gate)
            {
                reports.Add(value);
            }
        }
    }

    /// <summary>Pauses the walk after a set number of reads across all workers, like a user clicking Pause.</summary>
    private sealed class PausingReads
    {
        private readonly ScanPauseGate pause;
        private readonly int pauseAfter;
        private int count;

        public PausingReads(ScanPauseGate pause, int pauseAfter)
        {
            this.pause = pause;
            this.pauseAfter = pauseAfter;
        }

        public void Record()
        {
            if (Interlocked.Increment(ref count) == pauseAfter)
            {
                pause.Pause();
            }
        }
    }

    private sealed class PausingSource : IScanDirectorySource
    {
        private readonly IScanDirectorySource inner;
        private readonly PausingReads reads;

        public PausingSource(IScanDirectorySource inner, PausingReads reads)
        {
            this.inner = inner;
            this.reads = reads;
        }

        public IReadOnlyList<ScanEntry> Entries => inner.Entries;

        public void Read(string directoryPath, CancellationToken token)
        {
            reads.Record();
            inner.Read(directoryPath, token);
        }
    }
}
