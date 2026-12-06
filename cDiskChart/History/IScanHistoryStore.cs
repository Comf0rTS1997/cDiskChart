using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Blocking and serialized internally, so callers run it on a background thread.</summary>
public interface IScanHistoryStore
{
    /// <summary>Compares root with the snapshot saved for the same root path, then replaces that snapshot with root; null when there was no usable earlier snapshot.</summary>
    ScanHistoryDiff? CompareAndSave(FileNode root, DateTimeOffset scannedAt, CancellationToken cancellationToken);

    /// <summary>Deletes every saved snapshot.</summary>
    void Clear();

    /// <summary>Deletes the snapshot saved for rootPath; no snapshot is a no-op.</summary>
    void Forget(string rootPath);

    /// <summary>Reads only the header of each saved snapshot, in no particular order; damaged and foreign files are skipped.</summary>
    IReadOnlyList<ScanHistorySavedScan> ListSaved();

    /// <summary>Rebuilds the tree saved for rootPath; null when there is none, and a damaged snapshot throws.</summary>
    ScanHistorySavedTree? Load(string rootPath, CancellationToken cancellationToken);
}
