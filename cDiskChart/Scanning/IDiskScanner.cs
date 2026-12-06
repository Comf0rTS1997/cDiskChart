using cDiskChart.Models;

namespace cDiskChart.Scanning;

public interface IDiskScanner
{
    /// <summary>Runs off the caller's thread and waits while the gate is paused; cancel throws OperationCanceledException.</summary>
    Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct);
}
