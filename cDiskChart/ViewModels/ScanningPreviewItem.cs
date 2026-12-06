using cDiskChart.Models;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>One top-level folder of the live preview; Fraction is its share of everything scanned so far.</summary>
public sealed record ScanningPreviewItem(string Name, string SizeText, double Fraction)
{
    /// <summary>The card lists only the biggest folders, so a drive with hundreds of them stays readable.</summary>
    public const int MaxCount = 8;

    /// <summary>Snapshot children are already largest first, so taking the first folders suffices.</summary>
    internal static IReadOnlyList<ScanningPreviewItem> ListLargest(FileNode snapshot)
    {
        var scannedBytes = snapshot.Size - snapshot.Children.Where(child => child.IsSynthetic).Sum(child => child.Size);
        return snapshot.Children
            .Where(child => !child.IsSynthetic)
            .Take(MaxCount)
            .Select(child => new ScanningPreviewItem(child.Name, SizeFormatter.Format(child.Size), scannedBytes == 0 ? 0.0 : (double)child.Size / scannedBytes))
            .ToList();
    }
}
