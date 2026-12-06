using System.IO;
using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Rebuilds the tree a snapshot holds with an explicit stack, so very deep trees cannot overflow the call stack.</summary>
internal static class ScanHistoryLoad
{
    // A corrupt count must not allocate a huge list before the checksum at the end can reject the snapshot.
    private const int MaxReservedChildren = 64 * 1024;

    /// <summary>Reads the whole body, so on return the snapshot has passed its checksum.</summary>
    public static FileNode Run(ScanHistoryReader reader, string rootPath, CancellationToken cancellationToken)
    {
        var root = FileNode.CreateRoot(rootPath, DateTime.MinValue);
        var open = new Stack<(FileNode Directory, int ChildrenLeft)>();
        Open(open, root, ReadRootChildCount(reader));
        while (open.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (directory, childrenLeft) = open.Pop();
            if (childrenLeft == 0)
            {
                continue;
            }

            open.Push((directory, childrenLeft - 1));
            reader.ReadRecord();
            var child = CreateNode(reader);
            directory.AddChildUnordered(child);
            if (child.IsDirectory)
            {
                Open(open, child, reader.ChildCount);
            }
        }

        reader.VerifyEnd();
        root.AggregateSubtree();
        return root;
    }

    private static int ReadRootChildCount(ScanHistoryReader reader)
    {
        reader.ReadRecord();
        if (!reader.IsDirectory)
        {
            throw new InvalidDataException("Snapshot root is not a folder.");
        }

        return reader.ChildCount;
    }

    private static void Open(Stack<(FileNode Directory, int ChildrenLeft)> open, FileNode directory, int childCount)
    {
        directory.ReserveChildren(Math.Min(childCount, MaxReservedChildren));
        open.Push((directory, childCount));
    }

    // A snapshot keeps no dates, so every rebuilt node gets the minimum as its unknown modified time.
    private static FileNode CreateNode(ScanHistoryReader reader)
    {
        var name = reader.Name.ToString();
        return reader.IsDirectory
            ? FileNode.CreateDirectory(name, DateTime.MinValue)
            : FileNode.CreateFile(name, reader.Size, DateTime.MinValue);
    }
}
