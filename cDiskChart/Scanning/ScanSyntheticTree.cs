using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>Runs the real scan pipeline over a generated tree so responsiveness is measurable without disk.</summary>
internal sealed class ScanSyntheticTree : IDiskScanner
{
    private readonly ScanSyntheticShape shape;

    public ScanSyntheticTree(ScanSyntheticShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentOutOfRangeException.ThrowIfLessThan(shape.DirectoryCount, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(shape.FilesPerDirectory);
        ArgumentOutOfRangeException.ThrowIfLessThan(shape.SubdirectoriesPerDirectory, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(shape.DelayPerDirectory, TimeSpan.Zero);
        this.shape = shape;
    }

    /// <summary>The path only names the root; nothing under it is read.</summary>
    public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(pause);
        return Task.Run(() => BuildAsync(path, progress, pause, ct), ct);
    }

    private async Task<FileNode> BuildAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
    {
        var root = FileNode.CreateRoot(path, ScanSyntheticSource.BaseTime);
        var budget = new ScanSyntheticBudget(shape.DirectoryCount - 1L);

        // No disk sits behind the tree, so it runs with the most parallel count a real scan can reach.
        var workerCount = ScanWorkerPolicy.GetWorkerCount(ScanDriveKind.NoSeekPenalty, Environment.ProcessorCount);
        using var session = new ScanSession(root, progress, pause, ct, () => new ScanSyntheticSource(shape, budget), null, workerCount);
        return await session.RunAsync().ConfigureAwait(false);
    }
}
