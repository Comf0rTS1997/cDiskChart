using System.IO;
using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>Counts hard-linked files once and skips links, so totals match what the volume stores.</summary>
public sealed class DiskScanner : IDiskScanner
{
    public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(pause);

        // Even the existence check can hang on a dead share, so nothing runs on the caller's thread.
        return Task.Run(() => ScanOnPoolAsync(path, progress, pause, ct), ct);
    }

    private static async Task<FileNode> ScanOnPoolAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Directory '{fullPath}' does not exist.");
        }

        var root = FileNode.CreateRoot(fullPath, Directory.GetLastWriteTime(fullPath));
        var hardLinks = ScanHardLinkRegistry.CreateForVolume(fullPath);
        var workerCount = ScanWorkerPolicy.GetWorkerCount(ScanDriveKindDetector.Detect(fullPath), Environment.ProcessorCount);
        using var session = new ScanSession(root, progress, pause, ct, CreateReader, hardLinks, workerCount);
        return await session.RunAsync().ConfigureAwait(false);
    }

    private static IScanDirectorySource CreateReader()
    {
        return new ScanDirectoryReader(ScanReadMode.Extended);
    }
}
