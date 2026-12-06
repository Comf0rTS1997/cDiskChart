using System.IO;
using System.Security.Cryptography;
using System.Text;
using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>The snapshot file of one scan root, replaced atomically through a temporary file beside it.</summary>
internal sealed class ScanHistorySnapshot
{
    public const string Extension = ".snapshot";
    public const string TemporaryExtension = ".tmp";

    private const string TemporaryIdFormat = "N";
    private const string TemporaryIdSeparator = ".";

    // Doubling from the first delay, the retries wait about 300 ms in total before the last attempt.
    private const int ReplaceAttempts = 6;

    private static readonly TimeSpan firstReplaceRetryDelay = TimeSpan.FromMilliseconds(10);

    private readonly string directory;
    private readonly string rootPath;
    private readonly string path;

    public ScanHistorySnapshot(string directory, string scanRootPath)
    {
        this.directory = directory;
        rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(scanRootPath));
        path = Path.Combine(directory, GetFileName(rootPath));
    }

    /// <summary>Without useBaseline the old snapshot is not read, which is how a damaged one gets overwritten.</summary>
    public ScanHistoryDiff? Replace(FileNode root, DateTimeOffset scannedAt, bool useBaseline, CancellationToken cancellationToken)
    {
        var temporaryPath = path + TemporaryIdSeparator + Guid.NewGuid().ToString(TemporaryIdFormat) + TemporaryExtension;
        var replaced = false;
        Directory.CreateDirectory(directory);
        try
        {
            var diff = Write(root, scannedAt, temporaryPath, useBaseline, cancellationToken);
            MoveIntoPlace(temporaryPath, cancellationToken);
            replaced = true;
            return diff;
        }
        finally
        {
            // Cancelled or failed saves leave the previous snapshot untouched.
            if (!replaced)
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>A missing snapshot or directory is left as it is.</summary>
    public void Delete()
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        // Unlike Replace it needs no retry, because antivirus and indexers open the file sharing delete, which lets a delete through.
        File.Delete(path);
    }

    /// <summary>Null when there is no snapshot; Load then rebuilds the tree from the copy without holding the file.</summary>
    public MemoryStream? Copy()
    {
        return ScanHistoryReader.Copy(path);
    }

    /// <summary>Takes over the copy; null when it was saved for another root, and a damaged one throws.</summary>
    public ScanHistorySavedTree? Load(Stream copy, CancellationToken cancellationToken)
    {
        using var reader = ScanHistoryReader.Open(copy, rootPath);
        if (reader == null)
        {
            return null;
        }

        return new ScanHistorySavedTree(ScanHistoryLoad.Run(reader, rootPath, cancellationToken), reader.ScannedAt);
    }

    // Upper-casing first makes paths that differ only in case share one snapshot, as they do on Windows.
    public static string GetFileName(string rootPath)
    {
        var key = Encoding.UTF8.GetBytes(rootPath.ToUpperInvariant());
        return Convert.ToHexString(SHA256.HashData(key)) + Extension;
    }

    private static bool TryMove(string sourcePath, string destinationPath)
    {
        try
        {
            File.Move(sourcePath, destinationPath, true);
            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    // Free and hidden space are not saved, so they are left out here too, matching the file sizes the walk writes.
    private static long GetScannedBytes(FileNode root)
    {
        return root.Size - root.Children.Where(child => child.IsSynthetic).Sum(child => child.Size);
    }

    private ScanHistoryDiff? Write(FileNode root, DateTimeOffset scannedAt, string temporaryPath, bool useBaseline, CancellationToken cancellationToken)
    {
        using var baseline = useBaseline ? ScanHistoryReader.Open(path, rootPath) : null;
        using var writer = new ScanHistoryWriter(temporaryPath, rootPath, scannedAt, GetScannedBytes(root));
        var growth = new ScanHistoryWalk(writer, baseline, cancellationToken).Run(root);
        return baseline == null || growth == null ? null : new ScanHistoryDiff(growth, baseline.ScannedAt);
    }

    // A replace fails while anyone holds the old file open, and antivirus or indexers do so briefly after every write.
    private void MoveIntoPlace(string temporaryPath, CancellationToken cancellationToken)
    {
        var delay = firstReplaceRetryDelay;
        for (var attempt = 1; attempt < ReplaceAttempts; attempt++)
        {
            if (TryMove(temporaryPath, path))
            {
                return;
            }

            cancellationToken.WaitHandle.WaitOne(delay);
            cancellationToken.ThrowIfCancellationRequested();
            delay *= 2;
        }

        // The last attempt lets its exception through, so a lasting permission problem still reaches the user.
        File.Move(temporaryPath, path, true);
    }
}
