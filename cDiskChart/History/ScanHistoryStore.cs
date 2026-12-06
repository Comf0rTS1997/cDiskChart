using System.IO;
using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Keeps one compressed snapshot per scan root and diffs each new scan against it in a single pass.</summary>
public sealed class ScanHistoryStore : IScanHistoryStore
{
    private const string AnyName = "*";

    private readonly object gate = new();
    private readonly string directory;

    /// <summary>The directory is created on the first save.</summary>
    public ScanHistoryStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        this.directory = directory;
    }

    public ScanHistoryDiff? CompareAndSave(FileNode root, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (!root.IsDirectory)
        {
            throw new ArgumentException("Only a scanned folder has a history.", nameof(root));
        }

        var snapshot = new ScanHistorySnapshot(directory, root.FullPath);
        lock (gate)
        {
            try
            {
                return snapshot.Replace(root, scannedAt, true, cancellationToken);
            }
            catch (Exception exception) when (ScanHistoryFormat.IsDamagedSnapshot(exception))
            {
                // A damaged snapshot is no baseline, so this scan just overwrites it.
                return snapshot.Replace(root, scannedAt, false, cancellationToken);
            }
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            DeleteFiles(AnyName + ScanHistorySnapshot.Extension);
            DeleteFiles(AnyName + ScanHistorySnapshot.TemporaryExtension);
        }
    }

    public void Forget(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var snapshot = new ScanHistorySnapshot(directory, rootPath);
        lock (gate)
        {
            snapshot.Delete();
        }
    }

    public IReadOnlyList<ScanHistorySavedScan> ListSaved()
    {
        var saved = new List<ScanHistorySavedScan>();

        // Gated because a save cannot replace a file a header read holds open; headers are tiny, so the hold is short.
        lock (gate)
        {
            if (!Directory.Exists(directory))
            {
                return saved;
            }

            foreach (var file in Directory.EnumerateFiles(directory, AnyName + ScanHistorySnapshot.Extension))
            {
                var scan = ReadSavedScan(file);
                if (scan != null)
                {
                    saved.Add(scan);
                }
            }
        }

        return saved;
    }

    public ScanHistorySavedTree? Load(string rootPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var snapshot = new ScanHistorySnapshot(directory, rootPath);
        MemoryStream? copy;

        // A save cannot replace a file that is still open, so only the quick copy is gated and the long rebuild is not.
        lock (gate)
        {
            copy = snapshot.Copy();
        }

        return copy == null ? null : snapshot.Load(copy, cancellationToken);
    }

    private static ScanHistorySavedScan? ReadSavedScan(string file)
    {
        try
        {
            // Null when another instance cleared the file after it was listed.
            using var reader = ScanHistoryReader.Open(file);
            if (reader == null || !IsNamedFor(file, reader.RootPath))
            {
                return null;
            }

            return new ScanHistorySavedScan(reader.RootPath, reader.ScannedAt, reader.ScannedBytes);
        }
        catch (Exception exception) when (ScanHistoryFormat.IsDamagedSnapshot(exception))
        {
            return null;
        }
    }

    // A file not named for its own root would never be found by Load, so it is foreign or misplaced.
    private static bool IsNamedFor(string file, string rootPath)
    {
        return Path.GetFileName(file).Equals(ScanHistorySnapshot.GetFileName(rootPath), StringComparison.OrdinalIgnoreCase);
    }

    private void DeleteFiles(string searchPattern)
    {
        foreach (var file in Directory.EnumerateFiles(directory, searchPattern))
        {
            File.Delete(file);
        }
    }
}
