using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests.ViewModels;

/// <summary>Builds snapshots through the scanner's own preview tree, so view model tests get exactly what a scan delivers.</summary>
internal static class ScanningPreviewTestSnapshot
{
    public const string RootPath = @"X:\data";
    public const string FolderPrefix = "folder";

    public static FileNode Create(long rootFileBytes, params long[] folderBytes)
    {
        var tree = new ScanPreviewTree(FileNode.CreateRoot(RootPath, DateTime.MinValue));
        tree.Root.Add(1, rootFileBytes);
        for (var index = 0; index < folderBytes.Length; index++)
        {
            tree.Enter(tree.Root, FolderName(index), DateTime.MinValue).Add(1, folderBytes[index]);
        }

        return tree.Snapshot();
    }

    public static string FolderName(int index)
    {
        return FolderPrefix + index.ToString(CultureInfo.InvariantCulture);
    }
}
