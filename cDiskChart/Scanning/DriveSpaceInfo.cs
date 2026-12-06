using cDiskChart.Models;

namespace cDiskChart.Scanning;

public static class DriveSpaceInfo
{
    /// <summary>Free and Hidden children make the wheel add up to drive capacity; empty ones are omitted.</summary>
    public static FileNode AddDriveSynthetics(FileNode root, long totalBytes, long freeBytes)
    {
        ValidateArguments(root, totalBytes, freeBytes);
        if (root.Children.Any(child => child.IsSynthetic))
        {
            throw new InvalidOperationException("Drive space was already added to this root.");
        }

        ApplySpace(root, totalBytes, freeBytes);
        return root;
    }

    /// <summary>Deleting changes free space without a rescan, so Free and Hidden are redone in place.</summary>
    public static void Refresh(FileNode root, long totalBytes, long freeBytes)
    {
        ValidateArguments(root, totalBytes, freeBytes);
        ApplySpace(root, totalBytes, freeBytes);
        root.RaiseSubtreeChanged();
    }

    private static void ValidateArguments(FileNode root, long totalBytes, long freeBytes)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegative(totalBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(freeBytes);
        if (root.Parent != null)
        {
            throw new ArgumentException("Drive space can only be added to a root node.", nameof(root));
        }
    }

    private static void ApplySpace(FileNode root, long totalBytes, long freeBytes)
    {
        var scannedBytes = root.Size - root.Children.Where(child => child.IsSynthetic).Sum(child => child.Size);

        // Free and total can come from different bases (quotas), so free is capped rather than rejected.
        var cappedFreeBytes = Math.Min(freeBytes, totalBytes);

        // Writes during the scan and file system metadata can push scanned past used, so hidden space is clamped.
        var hiddenBytes = Math.Max(0, totalBytes - cappedFreeBytes - scannedBytes);
        SetSynthetic(root, FileCategory.Hidden, hiddenBytes);
        SetSynthetic(root, FileCategory.FreeSpace, cappedFreeBytes);
    }

    private static void SetSynthetic(FileNode root, FileCategory category, long size)
    {
        var existing = root.Children.FirstOrDefault(child => child.IsSynthetic && child.Category == category);
        if (existing == null)
        {
            if (size > 0)
            {
                root.AddChild(FileNode.CreateSynthetic(category, size));
            }

            return;
        }

        if (size == 0)
        {
            existing.Detach();
            return;
        }

        existing.ChangeSize(size);
    }
}
