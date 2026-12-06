namespace cDiskChart.Scanning;

internal enum ScanReadMode
{
    /// <summary>One query also yields file IDs and reparse tags; workers fall back if it is refused.</summary>
    Extended,

    /// <summary>Plain FileSystemEnumerable enumeration without file IDs, so hard links are not deduplicated.</summary>
    Fallback,
}
