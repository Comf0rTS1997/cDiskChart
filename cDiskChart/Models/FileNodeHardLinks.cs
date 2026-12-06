namespace cDiskChart.Models;

/// <summary>Kept per tree so deleting the link that owns the bytes can hand them to a survivor.</summary>
internal sealed class FileNodeHardLinks
{
    private readonly Dictionary<FileNode, Group> groupsByOwner = new(ReferenceEqualityComparer.Instance);

    public int GroupCount => groupsByOwner.Count;

    /// <summary>The lowest ordinal path owns the bytes, so the result never depends on scan thread timing.</summary>
    public void AddGroup(IReadOnlyList<FileNode> links, long length)
    {
        var owner = PickOwner(links) ?? throw new ArgumentException("A hard-link group needs at least one link.", nameof(links));
        foreach (var link in links)
        {
            link.SetHardLinkRole(ReferenceEquals(link, owner), length);
        }

        groupsByOwner.Add(owner, new Group(links, length));
    }

    /// <summary>Survivors must still hang under top; links detached earlier are no longer on disk.</summary>
    public IReadOnlyList<FileNode> PromoteSurvivors(FileNode detached, FileNode top)
    {
        var promoted = new List<FileNode>();
        if (groupsByOwner.Count == 0)
        {
            return promoted;
        }

        var pending = new Stack<FileNode>();
        pending.Push(detached);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }

            if (!groupsByOwner.Remove(node, out var group))
            {
                continue;
            }

            var survivor = PickOwner(group.Links.Where(link => ReferenceEquals(link.GetTop(), top)));
            groupsByOwner.Add(survivor ?? node, group);
            if (survivor != null)
            {
                survivor.PromoteHardLink(group.Length);
                promoted.Add(survivor);
            }
        }

        return promoted;
    }

    private static FileNode? PickOwner(IEnumerable<FileNode> links)
    {
        return links.MinBy(link => link.FullPath, StringComparer.Ordinal);
    }

    private sealed record Group(IReadOnlyList<FileNode> Links, long Length);
}
