using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Walked in slices so a filter on a huge tree never blocks the UI.</summary>
public sealed class SunburstMatchIndex
{
    private readonly HashSet<FileNode> matchedDirectories = new(ReferenceEqualityComparer.Instance);

    private readonly Stack<FileNode> pending = new();

    public SunburstMatchIndex(FileNode root, SunburstFilter filter)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(filter);
        Root = root;
        Filter = filter;
        pending.Push(root);
    }

    public FileNode Root { get; }

    public SunburstFilter Filter { get; }

    public bool IsComplete => pending.Count == 0;

    public static SunburstMatchIndex Build(FileNode root, SunburstFilter filter)
    {
        var index = new SunburstMatchIndex(root, filter);
        index.Advance(int.MaxValue);
        return index;
    }

    /// <summary>Bounded per call so the UI thread can handle input between slices.</summary>
    public bool Advance(int maxNodes)
    {
        for (int visited = 0; visited < maxNodes && pending.Count > 0; visited++)
        {
            FileNode node = pending.Pop();
            if (Filter.Matches(node))
            {
                MarkWithAncestors(node);
            }

            IReadOnlyList<FileNode> children = node.Children;
            for (int index = 0; index < children.Count; index++)
            {
                pending.Push(children[index]);
            }
        }

        return IsComplete;
    }

    public bool Covers(FileNode node)
    {
        return SunburstTree.IsWithin(node, Root);
    }

    /// <summary>Files check themselves, so the index only stores directories.</summary>
    public bool SubtreeMatches(FileNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.IsDirectory ? matchedDirectories.Contains(node) : Filter.Matches(node);
    }

    // Stops at the first already-marked ancestor, so marking costs O(new marks) overall.
    private void MarkWithAncestors(FileNode node)
    {
        for (FileNode? current = node.IsDirectory ? node : node.Parent; current is not null; current = current.Parent)
        {
            if (!matchedDirectories.Add(current) || ReferenceEquals(current, Root))
            {
                return;
            }
        }
    }
}
