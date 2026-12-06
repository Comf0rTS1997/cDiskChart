using cDiskChart.History;
using cDiskChart.Models;

namespace cDiskChart.Tests;

/// <summary>Builds deep and large trees for history tests and inspects the store directory.</summary>
internal static class ScanHistoryTestTree
{
    public const string HistoryFolderName = "history";

    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    public static string GetStorePath(ScanTestDirectory directory)
    {
        return directory.GetPath(HistoryFolderName);
    }

    public static ScanHistoryStore CreateStore(ScanTestDirectory directory)
    {
        return new ScanHistoryStore(GetStorePath(directory));
    }

    public static string[] GetFiles(ScanTestDirectory directory, string extension)
    {
        var storePath = GetStorePath(directory);
        return Directory.Exists(storePath) ? Directory.GetFiles(storePath, "*" + extension) : Array.Empty<string>();
    }

    /// <summary>A chain of folders d0\d1\...; the last holds the given files.</summary>
    public static FileNode Deep(string rootPath, int levels, params FileNode[] leaves)
    {
        var root = FileNode.CreateRoot(rootPath, modified);
        var current = root;
        for (var level = 0; level < levels; level++)
        {
            var next = FileNode.CreateDirectory("d" + level, modified);
            current.AddChildUnordered(next);
            current = next;
        }

        foreach (var leaf in leaves)
        {
            current.AddChildUnordered(leaf);
        }

        root.AggregateSubtree();
        return root;
    }

    /// <summary>Folders f0..fN each hold files named n0..nM; sizeOf picks each file's size by folder and file index.</summary>
    public static FileNode Wide(string rootPath, int folders, int filesPerFolder, Func<int, int, long> sizeOf)
    {
        var root = FileNode.CreateRoot(rootPath, modified);
        for (var folder = 0; folder < folders; folder++)
        {
            var directory = FileNode.CreateDirectory("f" + folder, modified);
            directory.ReserveChildren(filesPerFolder);
            for (var file = 0; file < filesPerFolder; file++)
            {
                directory.AddChildUnordered(FileNode.CreateFile("n" + file + ".dat", sizeOf(folder, file), modified));
            }

            root.AddChildUnordered(directory);
        }

        root.AggregateSubtree();
        return root;
    }

    public static FileNode SingleChild(FileNode node)
    {
        return Assert.Single(node.Children);
    }
}
