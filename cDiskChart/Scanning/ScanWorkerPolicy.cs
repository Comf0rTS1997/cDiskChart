namespace cDiskChart.Scanning;

/// <summary>Sizes scan parallelism to the drive, so a scan saturates neither a disk's heads nor the user's machine.</summary>
internal static class ScanWorkerPolicy
{
    private const int SeekPenaltyWorkers = 2;
    private const int MinNoSeekPenaltyWorkers = 2;
    private const int MaxNoSeekPenaltyWorkers = 8;
    private const int UnknownDriveWorkers = 4;

    /// <summary>The processor count is a parameter so every clamp edge is testable on any machine.</summary>
    public static int GetWorkerCount(ScanDriveKind kind, int processorCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(processorCount, 1);
        return kind switch
        {
            // Two keep one read queued while the other is parsed; more would only add head seeks.
            ScanDriveKind.SeekPenalty => SeekPenaltyWorkers,

            // Beyond eight, flash gains little while every extra worker competes with foreground I/O.
            ScanDriveKind.NoSeekPenalty => Math.Clamp(processorCount, MinNoSeekPenaltyWorkers, MaxNoSeekPenaltyWorkers),

            // Shares and opaque arrays get moderate parallelism that neither thrashes a hidden disk nor idles fast storage.
            ScanDriveKind.Unknown => UnknownDriveWorkers,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }
}
