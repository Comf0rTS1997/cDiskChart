namespace cDiskChart.Scanning;

/// <summary>Running totals of one preview folder; workers add whole flushes, never single files.</summary>
internal sealed class ScanPreviewFolder
{
    private long files;
    private long bytes;

    public ScanPreviewFolder(string name, string? fullPath, int depth, DateTime lastModified)
    {
        Name = name;
        FullPath = fullPath;
        Depth = depth;
        LastModified = lastModified;
    }

    public string Name { get; }

    /// <summary>Set only on the root, like FileNode keeps an explicit path only there.</summary>
    public string? FullPath { get; }

    public int Depth { get; }

    public DateTime LastModified { get; }

    /// <summary>Guarded by the owning ScanPreviewTree's lock.</summary>
    public List<ScanPreviewFolder> Children { get; } = new();

    public long Files => Interlocked.Read(ref files);

    public long Bytes => Interlocked.Read(ref bytes);

    public void Add(long fileCount, long byteCount)
    {
        Interlocked.Add(ref files, fileCount);
        Interlocked.Add(ref bytes, byteCount);
    }
}
