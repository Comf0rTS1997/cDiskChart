using System.IO;
using System.Runtime.CompilerServices;

namespace cDiskChart.Models;

/// <summary>Totals stay aggregated and children sorted, so views never re-sum the tree.</summary>
public sealed class FileNode
{
    private const long SingleFileCount = 1;

    private static readonly IReadOnlyList<FileNode> noChildren = Array.Empty<FileNode>();

    // Keyed by tree top so only hard-linked scans pay for the bookkeeping, not every node.
    private static readonly ConditionalWeakTable<FileNode, FileNodeHardLinks> hardLinksByTop = new();

    // Only roots, synthetics and detached nodes store a path; others derive it from Parent to save memory.
    private string? explicitPath;
    private List<FileNode>? children;
    private NodeKind kind;

    private FileNode(string name, string? explicitPath, NodeKind kind, long size, long fileCount, DateTime lastModified, FileCategory category)
    {
        Name = name;
        this.explicitPath = explicitPath;
        this.kind = kind;
        Size = size;
        FileCount = fileCount;
        LastModified = lastModified;
        Category = category;
    }

    /// <summary>Raised up the ancestor chain with the changed node, so a listener on the top sees every edit.</summary>
    public event Action<FileNode>? SubtreeChanged;

    // A byte keeps the node 8 bytes smaller, which adds up over millions of files.
    private enum NodeKind : byte
    {
        Directory,
        File,
        CloudOnlyFile,
        HardLinkDuplicateFile,
        Synthetic,
    }

    public string Name { get; }

    public string FullPath => explicitPath ?? Path.Join(Parent!.FullPath, Name);

    public bool IsDirectory => kind == NodeKind.Directory;

    public bool IsSynthetic => kind == NodeKind.Synthetic;

    /// <summary>Online-only cloud files store no data locally, so they count 0 bytes.</summary>
    public bool IsCloudOnly => kind == NodeKind.CloudOnlyFile;

    /// <summary>Another link owns the bytes; flips to false if that owner is detached first.</summary>
    public bool IsHardLinkDuplicate => kind == NodeKind.HardLinkDuplicateFile;

    /// <summary>Bytes on disk: logical length, but allocation for sparse, compressed and WOF files.</summary>
    public long Size { get; private set; }

    /// <summary>A file counts itself, so a parent's count is just the sum of its children's.</summary>
    public long FileCount { get; private set; }

    public FileNode? Parent { get; private set; }

    /// <summary>Kept largest first so views can take the top entries without sorting.</summary>
    public IReadOnlyList<FileNode> Children => children ?? noChildren;

    public FileCategory Category { get; }

    /// <summary>Also set for I/O errors, since either way the directory's contents are incomplete.</summary>
    public bool AccessDenied { get; private set; }

    public DateTime LastModified { get; }

    public double FractionOfParent
    {
        get
        {
            if (Parent == null)
            {
                return 1.0;
            }

            return Parent.Size == 0 ? 0.0 : (double)Size / Parent.Size;
        }
    }

    /// <summary>Detaching a hard link's owner hands its bytes to a surviving link, as the data stays on disk.</summary>
    public void Detach()
    {
        var formerParent = Parent ?? throw new InvalidOperationException($"Node '{Name}' has no parent to detach from.");
        formerParent.DetachChildren(new HashSet<FileNode> { this });
    }

    /// <summary>One pass over the children list, so detaching many siblings at once stays linear.</summary>
    public void DetachChildren(IReadOnlySet<FileNode> leaving)
    {
        long size = 0;
        long fileCount = 0;
        foreach (var child in leaving)
        {
            if (child.Parent != this)
            {
                throw new ArgumentException($"Node '{child.Name}' is not a child of '{Name}'.", nameof(leaving));
            }

            child.explicitPath = child.FullPath;
            size += child.Size;
            fileCount += child.FileCount;
        }

        children!.RemoveAll(leaving.Contains);
        foreach (var child in leaving)
        {
            child.Parent = null;
        }

        PropagateChange(this, -size, -fileCount);
        RaiseSubtreeChanged();
        PromoteHardLinkSurvivors(leaving);
    }

    public override string ToString()
    {
        return FullPath;
    }

    internal static FileNode CreateRoot(string fullPath, DateTime lastModified)
    {
        var name = Path.GetFileName(fullPath);
        return new FileNode(name.Length == 0 ? fullPath : name, fullPath, NodeKind.Directory, 0, 0, lastModified, FileCategory.Folder);
    }

    internal static FileNode CreateDirectory(string name, DateTime lastModified)
    {
        return new FileNode(name, null, NodeKind.Directory, 0, 0, lastModified, FileCategory.Folder);
    }

    internal static FileNode CreateFile(string name, long size, DateTime lastModified)
    {
        return new FileNode(name, null, NodeKind.File, size, SingleFileCount, lastModified, FileCategoryInfo.FromFileName(name));
    }

    internal static FileNode CreateCloudOnlyFile(string name, DateTime lastModified)
    {
        return new FileNode(name, null, NodeKind.CloudOnlyFile, 0, SingleFileCount, lastModified, FileCategoryInfo.FromFileName(name));
    }

    /// <summary>A folder whose totals are given rather than summed, so a live scan preview needs none of its files.</summary>
    internal static FileNode CreateSummary(string name, string? fullPath, long size, long fileCount, DateTime lastModified)
    {
        return new FileNode(name, fullPath, NodeKind.Directory, size, fileCount, lastModified, FileCategory.Folder);
    }

    internal static FileNode CreateSynthetic(FileCategory category, long size)
    {
        return new FileNode(FileCategoryInfo.GetDisplayName(category), string.Empty, NodeKind.Synthetic, size, 0, DateTime.MinValue, category);
    }

    internal static void AttachHardLinks(FileNode top, FileNodeHardLinks hardLinks)
    {
        hardLinksByTop.AddOrUpdate(top, hardLinks);
    }

    /// <summary>Skips totals and ordering so bulk building stays linear; call AggregateSubtree afterwards.</summary>
    internal void AddChildUnordered(FileNode child)
    {
        child.Parent = this;
        children ??= new List<FileNode>();
        children.Add(child);
    }

    /// <summary>Sizing the list once avoids regrowth and a TrimExcess copy for every scanned directory.</summary>
    internal void ReserveChildren(int capacity)
    {
        if (capacity == 0)
        {
            return;
        }

        children ??= new List<FileNode>(capacity);
        children.EnsureCapacity(capacity);
    }

    /// <summary>Unlike AddChildUnordered this keeps totals and order valid, so it is safe after aggregation.</summary>
    internal void AddChild(FileNode child)
    {
        AddChildUnordered(child);
        MoveChildToSortedPosition(child);
        PropagateChange(this, child.Size, child.FileCount);
    }

    /// <summary>Callers raise SubtreeChanged themselves so a multi-node edit fires one notification.</summary>
    internal void ChangeSize(long newSize)
    {
        var delta = newSize - Size;
        Size = newSize;
        if (Parent == null)
        {
            return;
        }

        Parent.MoveChildToSortedPosition(this);
        PropagateChange(Parent, delta, 0);
    }

    internal void RaiseSubtreeChanged()
    {
        for (var ancestor = this; ancestor != null; ancestor = ancestor.Parent)
        {
            ancestor.SubtreeChanged?.Invoke(this);
        }
    }

    /// <summary>Only valid before AggregateSubtree, because ancestors are not adjusted.</summary>
    internal void SetHardLinkRole(bool ownsBytes, long length)
    {
        kind = ownsBytes ? NodeKind.File : NodeKind.HardLinkDuplicateFile;
        Size = ownsBytes ? length : 0;
    }

    internal void PromoteHardLink(long length)
    {
        kind = NodeKind.File;
        ChangeSize(length);
    }

    internal void MarkAccessDenied()
    {
        AccessDenied = true;
    }

    internal void AggregateSubtree()
    {
        // Iterative post-order keeps very deep trees from overflowing the stack.
        var pending = new Stack<(FileNode Node, bool ChildrenDone)>();
        pending.Push((this, false));
        while (pending.Count > 0)
        {
            var (node, childrenDone) = pending.Pop();
            if (node.children == null)
            {
                continue;
            }

            if (!childrenDone)
            {
                pending.Push((node, true));
                foreach (var child in node.children)
                {
                    pending.Push((child, false));
                }

                continue;
            }

            node.SumChildrenAndSort();
        }
    }

    internal FileNode GetTop()
    {
        var top = this;
        while (top.Parent != null)
        {
            top = top.Parent;
        }

        return top;
    }

    private void PromoteHardLinkSurvivors(IEnumerable<FileNode> detached)
    {
        var top = GetTop();
        if (!hardLinksByTop.TryGetValue(top, out var hardLinks))
        {
            return;
        }

        foreach (var node in detached)
        {
            foreach (var promoted in hardLinks.PromoteSurvivors(node, top))
            {
                promoted.Parent!.RaiseSubtreeChanged();
            }
        }
    }

    private static void PropagateChange(FileNode start, long sizeDelta, long countDelta)
    {
        for (var ancestor = start; ancestor != null; ancestor = ancestor.Parent)
        {
            ancestor.Size += sizeDelta;
            ancestor.FileCount += countDelta;
            ancestor.Parent?.MoveChildToSortedPosition(ancestor);
        }
    }

    private void SumChildrenAndSort()
    {
        long size = 0;
        long fileCount = 0;
        foreach (var child in children!)
        {
            size += child.Size;
            fileCount += child.FileCount;
        }

        Size = size;
        FileCount = fileCount;
        children!.Sort(CompareBySizeDescending);
        children.TrimExcess();
    }

    private void MoveChildToSortedPosition(FileNode child)
    {
        var list = children!;
        list.Remove(child);
        var index = list.FindIndex(sibling => sibling.Size < child.Size);
        list.Insert(index < 0 ? list.Count : index, child);
    }

    private static int CompareBySizeDescending(FileNode left, FileNode right)
    {
        return right.Size.CompareTo(left.Size);
    }
}
