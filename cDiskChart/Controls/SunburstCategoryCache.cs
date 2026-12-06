using System.Runtime.CompilerServices;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Weak keys let old scans be collected; depth bounds keep each lookup cheap.</summary>
internal sealed class SunburstCategoryCache
{
    private const int LastLevel = 1;

    private static readonly int categoryCount = Enum.GetValues<FileCategory>().Max(category => (int)category) + 1;

    private readonly ConditionalWeakTable<FileNode, Entry> entries = new();

    /// <summary>Depth-bounded so cost tracks what is on screen; no files seen means Folder.</summary>
    public FileCategory GetDominant(FileNode directory, int depthBudget)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return GetEntry(directory, Math.Max(LastLevel, depthBudget)).Dominant;
    }

    /// <summary>Ancestors are dropped too, because their totals included the changed bytes.</summary>
    public void Invalidate(FileNode changed)
    {
        for (FileNode? node = changed; node is not null; node = node.Parent)
        {
            entries.Remove(node);
        }
    }

    // Bytes past the depth budget are unknown, so they never outvote what was seen; Folder is only the fallback.
    private static FileCategory FindDominant(long[] totals)
    {
        FileCategory dominant = FileCategory.Folder;
        long best = 0L;
        for (int index = 0; index < totals.Length; index++)
        {
            if (index != (int)FileCategory.Folder && totals[index] > best)
            {
                best = totals[index];
                dominant = (FileCategory)index;
            }
        }

        return dominant;
    }

    private Entry GetEntry(FileNode directory, int depthBudget)
    {
        // The size stamp also catches a change whose SubtreeChanged event never reached this cache.
        if (entries.TryGetValue(directory, out Entry? cached)
            && cached.DepthBudget == depthBudget
            && cached.Size == directory.Size
            && cached.FileCount == directory.FileCount)
        {
            return cached;
        }

        var totals = new long[categoryCount];
        IReadOnlyList<FileNode> children = directory.Children;
        for (int index = 0; index < children.Count; index++)
        {
            Accumulate(children[index], depthBudget, totals);
        }

        var entry = new Entry(depthBudget, directory.Size, directory.FileCount, totals, FindDominant(totals));
        entries.AddOrUpdate(directory, entry);
        return entry;
    }

    // Child directories reuse their own cached totals, so each node is summed once per depth budget.
    private void Accumulate(FileNode child, int depthBudget, long[] totals)
    {
        long size = Math.Max(0L, child.Size);
        if (!child.IsDirectory)
        {
            totals[(int)child.Category] += size;
            return;
        }

        if (depthBudget <= LastLevel)
        {
            totals[(int)FileCategory.Folder] += size;
            return;
        }

        long[] childTotals = GetEntry(child, depthBudget - 1).Totals;
        for (int index = 0; index < childTotals.Length; index++)
        {
            totals[index] += childTotals[index];
        }
    }

    private sealed record Entry(int DepthBudget, long Size, long FileCount, long[] Totals, FileCategory Dominant);
}
