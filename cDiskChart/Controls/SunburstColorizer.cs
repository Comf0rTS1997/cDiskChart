using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>One place for colour rules so every mode shares the hatch and merged styles.</summary>
internal sealed class SunburstColorizer
{
    public const double HueStep = 3.0;

    // Starts the branch rainbow at blue so the largest top-level folder matches the Folder colour family.
    private const double HueOrigin = 215.0;

    private const int HueBuckets = (int)(SunburstLayout.FullCircle / HueStep);

    private const int VariantCount = 2;

    private const int FirstRing = 1;

    private const int NoHue = 0;

    private readonly SunburstColorMode mode;

    private readonly SunburstLayout layout;

    private readonly SunburstCategoryCache categoryCache;

    private readonly Dictionary<FileNode, int> branchHues = new(ReferenceEqualityComparer.Instance);

    public SunburstColorizer(SunburstColorMode mode, SunburstLayout layout, SunburstCategoryCache categoryCache)
    {
        this.mode = mode;
        this.layout = layout;
        this.categoryCache = categoryCache;
        if (mode == SunburstColorMode.Branch)
        {
            AssignBranchHues();
        }
    }

    public SunburstStyleKey CreateKey(SunburstArc arc, bool dimmed)
    {
        FileNode? node = arc.Node;
        if (node is null)
        {
            return CreatePlainKey(SunburstFillKind.SmallItems, dimmed);
        }

        if (node.Category == FileCategory.Hidden)
        {
            return CreatePlainKey(SunburstFillKind.Hidden, dimmed);
        }

        int variant = arc.SiblingIndex % VariantCount;
        if (mode == SunburstColorMode.Branch)
        {
            return new SunburstStyleKey(SunburstFillKind.Branch, FileCategory.Folder, FindBranchHue(node), arc.Ring, variant, dimmed);
        }

        FileCategory category = TryGetDominantCategory(node, arc.Ring, out FileCategory dominant) ? dominant : node.Category;
        return new SunburstStyleKey(SunburstFillKind.Category, category, NoHue, arc.Ring, variant, dimmed);
    }

    /// <summary>Only Category mode colours directories by content, so only it reports a dominant category.</summary>
    public bool TryGetDominantCategory(FileNode node, int ring, out FileCategory dominant)
    {
        dominant = FileCategory.Folder;
        if (mode != SunburstColorMode.Category || !node.IsDirectory)
        {
            return false;
        }

        // The walk stops one level past the outermost visible ring, so cost stays bounded by what is on screen.
        dominant = categoryCache.GetDominant(node, layout.MaxRings + 1 - ring);
        return true;
    }

    private static SunburstStyleKey CreatePlainKey(SunburstFillKind kind, bool dimmed)
    {
        return new SunburstStyleKey(kind, FileCategory.Other, NoHue, FirstRing, 0, dimmed);
    }

    private static bool IsBranchRoot(SunburstArc arc)
    {
        return arc.Node is { IsSynthetic: false };
    }

    private void AssignBranchHues()
    {
        IReadOnlyList<SunburstArc> topLevel = layout.GetRing(FirstRing);
        int branchCount = topLevel.Count(IsBranchRoot);
        if (branchCount == 0)
        {
            return;
        }

        double spacing = SunburstLayout.FullCircle / branchCount;
        int index = 0;
        foreach (SunburstArc arc in topLevel.Where(IsBranchRoot))
        {
            double hue = SunburstLayout.NormalizeAngle(HueOrigin + (index * spacing));
            int bucket = (int)Math.Round(hue / HueStep) % HueBuckets;
            branchHues[arc.Node!] = bucket * (int)HueStep;
            index++;
        }
    }

    private int FindBranchHue(FileNode node)
    {
        FileNode branch = node;
        while (branch.Parent is not null && !ReferenceEquals(branch.Parent, layout.Root))
        {
            branch = branch.Parent;
        }

        return branchHues.TryGetValue(branch, out int hue) ? hue : NoHue;
    }
}
