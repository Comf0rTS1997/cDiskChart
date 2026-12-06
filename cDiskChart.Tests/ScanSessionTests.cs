using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanSessionTests : IDisposable
{
    private const int FilesPerDirectory = 2;
    private const int Subdirectories = 3;
    private const int Directories = 40;
    private const int WorkerCount = 4;

    private readonly ScanPauseGate pause = new();

    public void Dispose()
    {
        pause.Dispose();
    }

    [Fact]
    public async Task RunAsync_ReadsEveryDirectoryOnBackgroundModeWorkerThreads()
    {
        var sources = new List<BackgroundModeRecordingSource>();
        using var session = CreateSession(sources, WorkerCount);

        await session.RunAsync();

        var modes = sources.SelectMany(source => source.BackgroundModes).ToList();
        Assert.Equal(Directories, modes.Count);
        Assert.All(modes, mode => Assert.True(mode));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public async Task RunAsync_CompletesTheWholeTreeWithExactlyTheGivenWorkerCount(int workerCount)
    {
        var sources = new List<BackgroundModeRecordingSource>();
        using var session = CreateSession(sources, workerCount);

        var root = await session.RunAsync();

        Assert.Equal(workerCount, sources.Count);
        Assert.Equal(Directories, SunburstTestTree.SelfAndDescendants(root).Count(node => node.IsDirectory));
        Assert.Equal(Directories * FilesPerDirectory, root.FileCount);
    }

    [Fact]
    public void Constructor_RejectsZeroWorkers()
    {
        var root = FileNode.CreateRoot(@"X:\session", ScanSyntheticSource.BaseTime);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ScanSession(root, new ScanRecordingProgress(), pause, CancellationToken.None, CreateUnusedSource, null, 0));
    }

    private ScanSession CreateSession(List<BackgroundModeRecordingSource> sources, int workerCount)
    {
        var budget = new ScanSyntheticBudget(Directories - 1);
        var shape = new ScanSyntheticShape(Directories, FilesPerDirectory, Subdirectories, TimeSpan.Zero);
        var root = FileNode.CreateRoot(@"X:\session", ScanSyntheticSource.BaseTime);
        return new ScanSession(root, new ScanRecordingProgress(), pause, CancellationToken.None, CreateSource, null, workerCount);

        IScanDirectorySource CreateSource()
        {
            var source = new BackgroundModeRecordingSource(new ScanSyntheticSource(shape, budget));
            lock (sources)
            {
                sources.Add(source);
            }

            return source;
        }
    }

    private static IScanDirectorySource CreateUnusedSource()
    {
        throw new InvalidOperationException("The session must not start workers.");
    }

    /// <summary>Records whether the reading thread is in background mode, since that keeps the UI and foreground I/O responsive.</summary>
    private sealed class BackgroundModeRecordingSource : IScanDirectorySource
    {
        private readonly IScanDirectorySource inner;

        public BackgroundModeRecordingSource(IScanDirectorySource inner)
        {
            this.inner = inner;
        }

        public List<bool> BackgroundModes { get; } = new();

        public IReadOnlyList<ScanEntry> Entries => inner.Entries;

        public void Read(string directoryPath, CancellationToken token)
        {
            BackgroundModes.Add(ScanTestNativeMethods.IsThreadInBackgroundMode());
            inner.Read(directoryPath, token);
        }
    }
}
