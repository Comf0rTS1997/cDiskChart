using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class FileNodeTests
{
    private const string RootPath = @"X:\root";
    private const long LeafSize = 400;
    private const long SiblingSize = 300;
    private const long UncleSize = 350;
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Fact]
    public void Detach_SubtractsSizeAndFileCountFromEveryAncestor()
    {
        var tree = TestTree.Create();

        tree.Leaf.Detach();

        Assert.Equal(SiblingSize, tree.Parent.Size);
        Assert.Equal(1, tree.Parent.FileCount);
        Assert.Equal(SiblingSize, tree.Grandparent.Size);
        Assert.Equal(SiblingSize + UncleSize, tree.Root.Size);
        Assert.Equal(2, tree.Root.FileCount);
        Assert.DoesNotContain(tree.Leaf, tree.Parent.Children);
        Assert.Null(tree.Leaf.Parent);
    }

    [Fact]
    public void Detach_RaisesSubtreeChangedOnFormerParentAndEachAncestor()
    {
        var tree = TestTree.Create();
        var raised = new List<(FileNode Source, FileNode Changed)>();
        foreach (var node in new[] { tree.Root, tree.Grandparent, tree.Parent, tree.Leaf })
        {
            node.SubtreeChanged += changed => raised.Add((node, changed));
        }

        tree.Leaf.Detach();

        Assert.Equal(new[] { tree.Parent, tree.Grandparent, tree.Root }, raised.Select(entry => entry.Source));
        Assert.All(raised, entry => Assert.Same(tree.Parent, entry.Changed));
    }

    [Fact]
    public void Detach_KeepsAncestorChildrenSortedLargestFirst()
    {
        var tree = TestTree.Create();
        Assert.Same(tree.Grandparent, tree.Root.Children[0]);

        tree.Leaf.Detach();

        Assert.Equal(new[] { tree.Uncle, tree.Grandparent }, tree.Root.Children);
    }

    [Fact]
    public void Detach_KeepsFullPathOfDetachedNode()
    {
        var tree = TestTree.Create();
        var expected = tree.Leaf.FullPath;

        tree.Leaf.Detach();

        Assert.Equal(expected, tree.Leaf.FullPath);
        Assert.Equal(Path.Join(RootPath, "grandparent", "parent", "leaf.bin"), expected);
    }

    [Fact]
    public void Detach_LeavesDetachedSubtreeIntact()
    {
        var tree = TestTree.Create();

        tree.Grandparent.Detach();

        Assert.Same(tree.Grandparent, tree.Parent.Parent);
        Assert.Equal(LeafSize + SiblingSize, tree.Grandparent.Size);
        Assert.Equal(UncleSize, tree.Root.Size);
    }

    [Fact]
    public void Detach_ThrowsWhenNodeHasNoParent()
    {
        var tree = TestTree.Create();

        Assert.Throws<InvalidOperationException>(() => tree.Root.Detach());
    }

    [Fact]
    public void FractionOfParent_IsSizeShareOfParentAndOneForRoot()
    {
        var tree = TestTree.Create();

        Assert.Equal(1.0, tree.Root.FractionOfParent);
        Assert.Equal((double)LeafSize / (LeafSize + SiblingSize), tree.Leaf.FractionOfParent, 6);
    }

    /// <summary>root -> grandparent -> parent -> {leaf, sibling}; root -> uncle.</summary>
    private sealed record TestTree(FileNode Root, FileNode Grandparent, FileNode Parent, FileNode Leaf, FileNode Sibling, FileNode Uncle)
    {
        public static TestTree Create()
        {
            var root = FileNode.CreateRoot(RootPath, modified);
            var grandparent = FileNode.CreateDirectory("grandparent", modified);
            var parent = FileNode.CreateDirectory("parent", modified);
            var leaf = FileNode.CreateFile("leaf.bin", LeafSize, modified);
            var sibling = FileNode.CreateFile("sibling.bin", SiblingSize, modified);
            var uncle = FileNode.CreateFile("uncle.bin", UncleSize, modified);
            root.AddChildUnordered(grandparent);
            root.AddChildUnordered(uncle);
            grandparent.AddChildUnordered(parent);
            parent.AddChildUnordered(sibling);
            parent.AddChildUnordered(leaf);
            root.AggregateSubtree();
            return new TestTree(root, grandparent, parent, leaf, sibling, uncle);
        }
    }
}
