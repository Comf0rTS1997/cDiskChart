using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>First node per file ID (~28 bytes per file), so a file's links can be grouped after the scan.</summary>
internal sealed class ScanHardLinkRegistry
{
    private const int ShardBits = 6;
    private const int ShardCount = 1 << ShardBits;
    private const int ShardShift = 64 - ShardBits;
    private const ulong FoldMultiplier = 0x9E3779B97F4A7C15;

    private readonly Shard[] shards = CreateShards();

    /// <summary>Null when the volume has no hard links, so the scan skips the per-file bookkeeping.</summary>
    public static ScanHardLinkRegistry? CreateForVolume(string rootPath)
    {
        if (!ScanDirectoryReader.TryGetVolumeFlags(rootPath, out var volumeFlags))
        {
            return null;
        }

        // Mount points are skipped, so the whole scan stays on the root's volume and one registry suffices.
        return (volumeFlags & ScanNativeMethods.FileSupportsHardLinks) != 0 ? new ScanHardLinkRegistry() : null;
    }

    /// <summary>False for a further link; unknown IDs never group, since they would merge unrelated files.</summary>
    public bool Register(UInt128 fileId, FileNode node)
    {
        if (fileId == UInt128.Zero || fileId == UInt128.MaxValue || fileId == ulong.MaxValue)
        {
            return true;
        }

        // NTFS IDs fit in 64 bits and fold to themselves; 128-bit ReFS IDs are mixed down to 64 bits.
        var key = (ulong)fileId ^ ((ulong)(fileId >> 64) * FoldMultiplier);
        var shard = shards[(key * FoldMultiplier) >> ShardShift];
        lock (shard)
        {
            return shard.Add(key, node);
        }
    }

    /// <summary>Call once all workers have finished; the first-seen link's size is the file's counted length.</summary>
    public FileNodeHardLinks BuildTreeLinks()
    {
        var hardLinks = new FileNodeHardLinks();
        foreach (var shard in shards)
        {
            foreach (var links in shard.Groups)
            {
                hardLinks.AddGroup(links, links[0].Size);
            }
        }

        return hardLinks;
    }

    private static Shard[] CreateShards()
    {
        var created = new Shard[ShardCount];
        for (var i = 0; i < created.Length; i++)
        {
            created[i] = new Shard();
        }

        return created;
    }

    private sealed class Shard
    {
        private readonly Dictionary<ulong, FileNode> firstLinks = new();
        private readonly Dictionary<ulong, List<FileNode>> groups = new();

        public IEnumerable<List<FileNode>> Groups => groups.Values;

        public bool Add(ulong key, FileNode node)
        {
            if (firstLinks.TryAdd(key, node))
            {
                return true;
            }

            if (!groups.TryGetValue(key, out var links))
            {
                links = new List<FileNode> { firstLinks[key] };
                groups.Add(key, links);
            }

            links.Add(node);
            return false;
        }
    }
}
