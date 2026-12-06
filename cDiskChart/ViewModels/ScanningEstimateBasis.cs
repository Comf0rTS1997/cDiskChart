namespace cDiskChart.ViewModels;

/// <summary>What the scan is measured against; with no known total only the directory queue is left.</summary>
public sealed record ScanningEstimateBasis(ScanningEstimateKind Kind, long ExpectedBytes, long ExpectedFiles)
{
    public bool IsApproximate => Kind == ScanningEstimateKind.DirectoryQueue;

    /// <summary>Zero unless the scan covers a whole drive, so the live preview can show its used and free space.</summary>
    public long DriveTotalBytes { get; init; }

    public long DriveFreeBytes { get; init; }

    public bool HasDriveSpace => DriveTotalBytes > 0;

    public static ScanningEstimateBasis ForDrive(long usedBytes)
    {
        return usedBytes > 0 ? new ScanningEstimateBasis(ScanningEstimateKind.DriveUsage, usedBytes, 0) : ForFolder();
    }

    /// <summary>Keeps the drive's totals even when nothing is used, since the preview shows free space either way.</summary>
    public static ScanningEstimateBasis ForDrive(long totalBytes, long freeBytes)
    {
        return ForDrive(Math.Max(0, totalBytes - freeBytes)) with { DriveTotalBytes = totalBytes, DriveFreeBytes = freeBytes };
    }

    public static ScanningEstimateBasis ForRescan(long bytes, long files)
    {
        return bytes > 0 || files > 0 ? new ScanningEstimateBasis(ScanningEstimateKind.PreviousScan, bytes, files) : ForFolder();
    }

    public static ScanningEstimateBasis ForFolder()
    {
        return new ScanningEstimateBasis(ScanningEstimateKind.DirectoryQueue, 0, 0);
    }
}
