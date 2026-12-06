using cDiskChart.Models;

namespace cDiskChart.ViewModels;

/// <summary>Iterative so trees of any depth are safe; cancellable walks return null so callers need no catch.</summary>
public static class ResultsTreeQueries
{
    private const int CancellationCheckMask = 0xFFF;

    /// <summary>A bounded min-heap keeps this O(n log limit) on trees with millions of nodes.</summary>
    public static IReadOnlyList<FileNode>? FindLargest(FileNode root, Func<FileNode, bool> predicate, int limit, CancellationToken cancellationToken)
    {
        var heap = new PriorityQueue<FileNode, long>(limit + 1);
        var completed = VisitDescendants(root, cancellationToken, node =>
        {
            if (!predicate(node))
            {
                return;
            }

            heap.Enqueue(node, node.Size);
            if (heap.Count > limit)
            {
                heap.Dequeue();
            }
        });

        if (!completed)
        {
            return null;
        }

        var largest = new FileNode[heap.Count];
        for (var index = largest.Length - 1; index >= 0; index--)
        {
            largest[index] = heap.Dequeue();
        }

        return largest;
    }

    /// <summary>Uncapped, because an export must contain every match and not only the ones the list shows.</summary>
    public static IReadOnlyList<FileNode> FindAll(FileNode root, Func<FileNode, bool> predicate)
    {
        var matches = new List<FileNode>();
        VisitDescendants(root, CancellationToken.None, node =>
        {
            if (predicate(node))
            {
                matches.Add(node);
            }
        });

        matches.Sort((left, right) => right.Size.CompareTo(left.Size));
        return matches;
    }

    /// <summary>Only files are summed, because a folder's size already is the sum of its files.</summary>
    public static IReadOnlyDictionary<FileCategory, long>? SumByCategory(FileNode root, CancellationToken cancellationToken)
    {
        var totals = new Dictionary<FileCategory, long>();
        var completed = VisitDescendants(root, cancellationToken, node => AddFileSize(totals, node));
        return completed ? totals : null;
    }

    public static void VisitSubtree(FileNode node, Action<FileNode> visit)
    {
        visit(node);
        VisitDescendants(node, CancellationToken.None, visit);
    }

    public static void AddFileSize(Dictionary<FileCategory, long> totals, FileNode node)
    {
        if (node.IsDirectory)
        {
            return;
        }

        totals[node.Category] = totals.GetValueOrDefault(node.Category) + node.Size;
    }

    private static bool VisitDescendants(FileNode root, CancellationToken cancellationToken, Action<FileNode> visit)
    {
        var visited = 0;
        var pending = new Stack<FileNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            foreach (var child in pending.Pop().Children)
            {
                // Checked in batches so cancellation stays cheap on trees with millions of nodes.
                if ((++visited & CancellationCheckMask) == 0 && cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                if (child.Children.Count > 0)
                {
                    pending.Push(child);
                }

                visit(child);
            }
        }

        return !cancellationToken.IsCancellationRequested;
    }
}
