namespace cDiskChart.Scanning;

/// <summary>Describes a generated tree; DelayPerDirectory stands in for slow directory I/O.</summary>
internal sealed record ScanSyntheticShape(int DirectoryCount, int FilesPerDirectory, int SubdirectoriesPerDirectory, TimeSpan DelayPerDirectory)
{
    private const int TypicalFilesPerDirectory = 20;
    private const int TypicalSubdirectoriesPerDirectory = 8;

    public long NodeCount => DirectoryCount * (1L + FilesPerDirectory);

    /// <summary>Typical user-tree proportions keep allocation and sorting costs close to a real scan.</summary>
    public static ScanSyntheticShape ForNodeCount(long nodeCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(nodeCount, 1L);
        var directories = (int)Math.Ceiling(nodeCount / (1.0 + TypicalFilesPerDirectory));
        return new ScanSyntheticShape(directories, TypicalFilesPerDirectory, TypicalSubdirectoriesPerDirectory, TimeSpan.Zero);
    }
}
