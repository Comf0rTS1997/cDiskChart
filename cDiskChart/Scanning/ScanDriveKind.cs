namespace cDiskChart.Scanning;

internal enum ScanDriveKind
{
    /// <summary>Network share, or a volume whose storage stack would not say how it seeks.</summary>
    Unknown,

    /// <summary>Spinning disk, where parallel random reads only add head seeks.</summary>
    SeekPenalty,

    /// <summary>SSD or NVMe, which serves parallel reads without seeking.</summary>
    NoSeekPenalty,
}
