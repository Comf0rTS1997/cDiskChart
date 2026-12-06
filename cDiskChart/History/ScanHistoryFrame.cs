using System.Buffers;
using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>One open folder of the walk, reused per depth so deep trees allocate nothing per folder.</summary>
internal sealed class ScanHistoryFrame
{
    private FileNode[] children = Array.Empty<FileNode>();
    private FileNode? directory;
    private FileNode? growth;
    private int count;
    private int next;

    /// <summary>Children of the matching old folder not yet read from the old snapshot.</summary>
    public int OldChildrenLeft { get; set; }

    /// <summary>True while the reader's current record is an old child still waiting for a later new name.</summary>
    public bool HoldsOldRecord { get; set; }

    public int ChildCount => count;

    public bool HasNextChild => next < count;

    /// <summary>Takes the growth node instead of creating one, which is how the root keeps the diff root.</summary>
    public void Open(FileNode directory, int oldChildCount, FileNode? growth)
    {
        this.directory = directory;
        OldChildrenLeft = oldChildCount;
        HoldsOldRecord = false;
        this.growth = growth;
        next = 0;
        count = 0;
        var source = directory.Children;
        if (source.Count == 0)
        {
            return;
        }

        children = ArrayPool<FileNode>.Shared.Rent(source.Count);
        for (var i = 0; i < source.Count; i++)
        {
            // Free and hidden space are recomputed per scan, so they are neither saved nor diffed.
            if (!source[i].IsSynthetic)
            {
                children[count++] = source[i];
            }
        }

        Array.Sort(children, 0, count, ScanHistoryNameOrder.Instance);
    }

    public FileNode NextChild()
    {
        return children[next++];
    }

    /// <summary>Folders are created on first growth, so unchanged folders cost nothing and are pruned.</summary>
    public void AddGrowth(FileNode node)
    {
        growth ??= FileNode.CreateDirectory(directory!.Name, directory.LastModified);
        growth.AddChildUnordered(node);
    }

    /// <summary>Returns the folder's growth, or null when nothing under it grew.</summary>
    public FileNode? Close()
    {
        if (children.Length > 0)
        {
            ArrayPool<FileNode>.Shared.Return(children, true);
            children = Array.Empty<FileNode>();
        }

        directory = null;
        var result = growth;
        growth = null;
        return result;
    }
}
