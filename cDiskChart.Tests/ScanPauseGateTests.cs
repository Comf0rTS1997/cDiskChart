using System.Diagnostics;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanPauseGateTests : IDisposable
{
    private const string RootPath = @"X:\paused";
    private const int Directories = 30;
    private const int FilesPerDirectory = 2;
    private const int Subdirectories = 3;
    private const int WorkerCount = 4;
    private const int LargeDirectoryFiles = 3000;
    private const int SlowDirectories = 100_000;
    private const int PollMilliseconds = 10;

    // Long enough for a worker that ignored the gate to read on; an unpaused walk of this size ends within milliseconds.
    private static readonly TimeSpan settleTime = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan hangLimit = TimeSpan.FromSeconds(10);

    // Generous so a busy test machine cannot flake; a paused worker normally wakes within a millisecond.
    private static readonly TimeSpan maxCancelLatency = TimeSpan.FromSeconds(1);

    private readonly ScanPauseGate pause = new();

    public void Dispose()
    {
        pause.Dispose();
    }

    [Fact]
    public void PauseAndResume_ToggleIsPaused_AndAnOpenGateDoesNotBlock()
    {
        var initiallyPaused = pause.IsPaused;
        pause.Pause();
        var paused = pause.IsPaused;
        pause.Resume();

        pause.WaitWhilePaused(CancellationToken.None);

        Assert.False(initiallyPaused);
        Assert.True(paused);
        Assert.False(pause.IsPaused);
    }

    [Fact]
    public async Task WaitWhilePaused_ThrowsOnceCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        pause.Pause();
        var wait = Task.Run(() => pause.WaitWhilePaused(cancellation.Token));
        await Task.Delay(settleTime);
        var stopwatch = Stopwatch.StartNew();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        Assert.True(stopwatch.Elapsed < maxCancelLatency, $"Wait took {stopwatch.Elapsed} to end after cancellation.");
    }

    [Fact]
    public async Task Session_PausedBeforeTheWalk_ReadsNothingUntilResumed()
    {
        var tally = new ReadTally(NoAction);
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, Subdirectories, TimeSpan.Zero);
        using var session = CreateSession(shape, tally, new ScanRecordingProgress(), WorkerCount);
        pause.Pause();

        var run = session.RunAsync();
        await Task.Delay(settleTime);
        var readsWhilePaused = tally.Count;
        var finishedWhilePaused = run.IsCompleted;
        pause.Resume();
        var root = await run.WaitAsync(hangLimit);

        Assert.Equal(0, readsWhilePaused);
        Assert.False(finishedWhilePaused);
        Assert.Equal(Directories, tally.Count);
        Assert.Equal(Directories * FilesPerDirectory, root.FileCount);
    }

    [Fact]
    public async Task Session_PausedMidWalk_StopsBeforeTheNextDirectory()
    {
        var tally = new ReadTally(pause.Pause);
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, Subdirectories, TimeSpan.Zero);
        using var session = CreateSession(shape, tally, new ScanRecordingProgress(), 1);

        var run = session.RunAsync();
        await Task.Delay(settleTime);
        var readsWhilePaused = tally.Count;
        var finishedWhilePaused = run.IsCompleted;
        pause.Resume();
        var root = await run.WaitAsync(hangLimit);

        Assert.Equal(1, readsWhilePaused);
        Assert.False(finishedWhilePaused);
        Assert.Equal(Directories * FilesPerDirectory, root.FileCount);
    }

    [Fact]
    public async Task Session_PausedInsideALargeDirectory_StopsAtTheFlushCheckpointWithItsFilesCounted()
    {
        var tally = new ReadTally(pause.Pause);
        var shape = new ScanSyntheticShape(1, LargeDirectoryFiles, Subdirectories, TimeSpan.Zero);
        var progress = new ScanRecordingProgress();
        using var session = CreateSession(shape, tally, progress, 1);

        var run = session.RunAsync();
        await WaitForReportedFilesAsync(progress, ScanSession.CounterFlushThreshold);
        await Task.Delay(settleTime);
        var filesWhilePaused = progress.Last!.Files;
        var finishedWhilePaused = run.IsCompleted;
        pause.Resume();
        var root = await run.WaitAsync(hangLimit);

        Assert.Equal(ScanSession.CounterFlushThreshold, filesWhilePaused);
        Assert.False(finishedWhilePaused);
        Assert.Equal(LargeDirectoryFiles, root.FileCount);
    }

    [Fact]
    public async Task ScanAsync_CanceledWhilePaused_ThrowsPromptly()
    {
        var shape = new ScanSyntheticShape(SlowDirectories, FilesPerDirectory, Subdirectories, TimeSpan.Zero);
        using var cancellation = new CancellationTokenSource();
        pause.Pause();
        var scan = new ScanSyntheticTree(shape).ScanAsync(RootPath, new ScanRecordingProgress(), pause, cancellation.Token);
        await Task.Delay(settleTime);
        var finishedWhilePaused = scan.IsCompleted;
        var stopwatch = Stopwatch.StartNew();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
        Assert.True(stopwatch.Elapsed < maxCancelLatency, $"Scan took {stopwatch.Elapsed} to stop after cancellation.");
        Assert.False(finishedWhilePaused);
    }

    private ScanSession CreateSession(ScanSyntheticShape shape, ReadTally tally, ScanRecordingProgress progress, int workerCount)
    {
        var budget = new ScanSyntheticBudget(shape.DirectoryCount - 1L);
        var root = FileNode.CreateRoot(RootPath, ScanSyntheticSource.BaseTime);
        return new ScanSession(root, progress, pause, CancellationToken.None, () => new CountingSource(new ScanSyntheticSource(shape, budget), tally), null, workerCount);
    }

    private static async Task WaitForReportedFilesAsync(ScanRecordingProgress progress, long files)
    {
        var stopwatch = Stopwatch.StartNew();
        while (progress.Last?.Files != files)
        {
            Assert.True(stopwatch.Elapsed < hangLimit, $"Progress never reported {files} files.");
            await Task.Delay(PollMilliseconds);
        }
    }

    private static void NoAction()
    {
    }

    /// <summary>Counts reads across workers and runs an action on the first, like a user pausing mid-walk.</summary>
    private sealed class ReadTally
    {
        private readonly Action onFirstRead;
        private int count;

        public ReadTally(Action onFirstRead)
        {
            this.onFirstRead = onFirstRead;
        }

        public int Count => Volatile.Read(ref count);

        public void Record()
        {
            if (Interlocked.Increment(ref count) == 1)
            {
                onFirstRead();
            }
        }
    }

    private sealed class CountingSource : IScanDirectorySource
    {
        private readonly IScanDirectorySource inner;
        private readonly ReadTally tally;

        public CountingSource(IScanDirectorySource inner, ReadTally tally)
        {
            this.inner = inner;
            this.tally = tally;
        }

        public IReadOnlyList<ScanEntry> Entries => inner.Entries;

        public void Read(string directoryPath, CancellationToken token)
        {
            tally.Record();
            inner.Read(directoryPath, token);
        }
    }
}
