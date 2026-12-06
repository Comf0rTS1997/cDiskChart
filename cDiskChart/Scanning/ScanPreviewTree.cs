using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>Folder totals down to PreviewDepth kept beside the live tree, so a snapshot never reads nodes the workers are filling.</summary>
internal sealed class ScanPreviewTree
{
    /// <summary>The preview is shown blurred, so the top-level folders are all it needs.</summary>
    public const int PreviewDepth = 1;

    private readonly object structureLock = new();

    public ScanPreviewTree(FileNode liveRoot)
    {
        Root = new ScanPreviewFolder(liveRoot.Name, liveRoot.FullPath, 0, liveRoot.LastModified);
    }

    public ScanPreviewFolder Root { get; }

    /// <summary>Returns the folder a new directory's files count toward: its own near the top, else its preview ancestor's.</summary>
    public ScanPreviewFolder Enter(ScanPreviewFolder parent, string name, DateTime lastModified)
    {
        if (parent.Depth >= PreviewDepth)
        {
            return parent;
        }

        var folder = new ScanPreviewFolder(name, null, parent.Depth + 1, lastModified);
        lock (structureLock)
        {
            parent.Children.Add(folder);
        }

        return folder;
    }

    /// <summary>Builds a new tree each time, so its receiver owns it and the workers never see it.</summary>
    public FileNode Snapshot()
    {
        return Build(Root);
    }

    // Recursion is bounded by PreviewDepth.
    private FileNode Build(ScanPreviewFolder folder)
    {
        var children = CopyChildren(folder).Select(Build).OrderByDescending(child => child.Size).ToList();
        var size = folder.Bytes + children.Sum(child => child.Size);
        var fileCount = folder.Files + children.Sum(child => child.FileCount);
        var node = FileNode.CreateSummary(folder.Name, folder.FullPath, size, fileCount, folder.LastModified);
        foreach (var child in children)
        {
            node.AddChildUnordered(child);
        }

        return node;
    }

    private ScanPreviewFolder[] CopyChildren(ScanPreviewFolder folder)
    {
        lock (structureLock)
        {
            return folder.Children.ToArray();
        }
    }
}
