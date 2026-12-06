namespace cDiskChart.Scanning;

/// <summary>Lets one scan pipeline run over the file system or a generated tree with the same threading.</summary>
internal interface IScanDirectorySource
{
    /// <summary>Valid until the next Read; kept even after a failed Read so partial results survive.</summary>
    IReadOnlyList<ScanEntry> Entries { get; }

    /// <summary>Throws UnauthorizedAccessException or IOException so callers flag the directory, not abort.</summary>
    void Read(string directoryPath, CancellationToken token);
}
