using cDiskChart.Models;

namespace cDiskChart.ViewModels;

/// <summary>Shared so the collector, deleter and results screen agree on what contains what.</summary>
public static class NodeSelection
{
    public static bool HasAncestorIn(FileNode node, IReadOnlySet<FileNode> candidates)
    {
        for (var ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (candidates.Contains(ancestor))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsAncestorOf(FileNode ancestor, FileNode node)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Nothing may be counted or deleted twice when a folder and its contents are both chosen.</summary>
    public static List<FileNode> WithoutNested(IEnumerable<FileNode> nodes)
    {
        var distinct = new HashSet<FileNode>(nodes);
        return distinct.Where(node => !HasAncestorIn(node, distinct)).ToList();
    }

    public static FileNode GetTopmost(FileNode node)
    {
        var top = node;
        while (top.Parent is not null)
        {
            top = top.Parent;
        }

        return top;
    }
}
