using cDiskChart.Models;

namespace cDiskChart.Tests;

/// <summary>Builds small FileNode trees for sunburst tests without touching the disk.</summary>
internal static class SunburstTestTree
{
    private const char PathSeparator = '\\';

    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    public static FileNode Root(string fullPath, params FileNode[] children)
    {
        var root = FileNode.CreateRoot(fullPath, modified);
        AddAll(root, children);
        root.AggregateSubtree();
        return root;
    }

    public static FileNode Dir(string name, params FileNode[] children)
    {
        var directory = FileNode.CreateDirectory(name, modified);
        AddAll(directory, children);
        return directory;
    }

    public static FileNode File(string name, long size)
    {
        return FileNode.CreateFile(name, size, modified);
    }

    public static FileNode CloudFile(string name)
    {
        return FileNode.CreateCloudOnlyFile(name, modified);
    }

    /// <summary>Walks child names separated by backslashes, e.g. "media\deep\a.mp4".</summary>
    public static FileNode Find(FileNode root, string relativePath)
    {
        var node = root;
        foreach (var name in relativePath.Split(PathSeparator))
        {
            node = node.Children.Single(child => child.Name == name);
        }

        return node;
    }

    public static IEnumerable<FileNode> SelfAndDescendants(FileNode root)
    {
        var pending = new Stack<FileNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }
    }

    private static void AddAll(FileNode parent, FileNode[] children)
    {
        foreach (var child in children)
        {
            parent.AddChildUnordered(child);
        }
    }
}
