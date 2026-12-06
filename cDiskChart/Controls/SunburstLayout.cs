using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Kept free of WPF so the geometry rules can be unit-tested.</summary>
public sealed class SunburstLayout
{
    public const double FullCircle = 360.0;

    public const double DefaultMinSweep = 0.5;

    private const int FirstRing = 1;

    private readonly List<SunburstArc> arcs = [];

    private readonly List<SunburstArc>[] rings;

    // Reference identity keeps lookups correct even if FileNode ever gains value equality.
    private readonly Dictionary<FileNode, SunburstArc> arcByNode = new(ReferenceEqualityComparer.Instance);

    private readonly double minSweep;

    private SunburstLayout(FileNode root, int maxRings, double minSweep)
    {
        Root = root;
        MaxRings = maxRings;
        this.minSweep = minSweep;
        rings = new List<SunburstArc>[maxRings];
        for (int index = 0; index < maxRings; index++)
        {
            rings[index] = [];
        }
    }

    public FileNode Root { get; }

    public int MaxRings { get; }

    /// <summary>Each ring stays in angle order so hit tests can binary-search it.</summary>
    public IReadOnlyList<SunburstArc> Arcs => arcs;

    public static SunburstLayout Build(FileNode root, int maxRings)
    {
        return Build(root, maxRings, DefaultMinSweep);
    }

    public static SunburstLayout Build(FileNode root, int maxRings, double minSweep)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRings, FirstRing);
        ArgumentOutOfRangeException.ThrowIfNegative(minSweep);
        var layout = new SunburstLayout(root, maxRings, minSweep);
        layout.LayoutChildren(root, FirstRing, 0.0, FullCircle);
        return layout;
    }

    /// <summary>Uses the same rules as Build so zoom animations line up with the drawn arcs.</summary>
    public static SunburstSpan? FindSpan(FileNode ancestor, FileNode descendant)
    {
        return FindSpan(ancestor, descendant, DefaultMinSweep);
    }

    public static SunburstSpan? FindSpan(FileNode ancestor, FileNode descendant, double minSweep)
    {
        ArgumentNullException.ThrowIfNull(ancestor);
        ArgumentNullException.ThrowIfNull(descendant);
        List<FileNode> chain = [];
        for (FileNode? current = descendant; !ReferenceEquals(current, ancestor); current = current.Parent)
        {
            if (current is null)
            {
                return null;
            }

            chain.Add(current);
        }

        double start = 0.0;
        double sweep = FullCircle;
        for (int index = chain.Count - 1; index >= 0; index--)
        {
            (start, sweep) = LocateChild(chain[index], start, sweep, minSweep);
        }

        return new SunburstSpan(start, sweep, chain.Count);
    }

    public static double NormalizeAngle(double angle)
    {
        double normalized = angle % FullCircle;
        return normalized < 0.0 ? normalized + FullCircle : normalized;
    }

    public IReadOnlyList<SunburstArc> GetRing(int ring)
    {
        if (ring < FirstRing || ring > MaxRings)
        {
            return [];
        }

        return rings[ring - FirstRing];
    }

    public SunburstArc? FindArc(FileNode node)
    {
        return arcByNode.TryGetValue(node, out SunburstArc? arc) ? arc : null;
    }

    /// <summary>Binary search of one ring, so hit testing never walks the tree.</summary>
    public SunburstArc? FindArc(int ring, double angle)
    {
        IReadOnlyList<SunburstArc> candidates = GetRing(ring);
        double normalized = NormalizeAngle(angle);
        int low = 0;
        int high = candidates.Count - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (candidates[middle].StartAngle <= normalized)
            {
                found = middle;
                low = middle + 1;
                continue;
            }

            high = middle - 1;
        }

        if (found < 0)
        {
            return null;
        }

        SunburstArc arc = candidates[found];
        return normalized < arc.EndAngle ? arc : null;
    }

    private static double DegreesPerByte(FileNode parent, double parentSweep)
    {
        long childTotal = 0;
        IReadOnlyList<FileNode> children = parent.Children;
        for (int index = 0; index < children.Count; index++)
        {
            childTotal += Math.Max(0L, children[index].Size);
        }

        // The larger total keeps children inside the parent even if sizes are momentarily inconsistent.
        double total = Math.Max(parent.Size, childTotal);
        return total > 0.0 ? parentSweep / total : 0.0;
    }

    private static (double Start, double Sweep) LocateChild(FileNode child, double parentStart, double parentSweep, double minSweep)
    {
        FileNode parent = child.Parent!;
        double degreesPerByte = DegreesPerByte(parent, parentSweep);
        double largeBefore = 0.0;
        double largeTotal = 0.0;
        double smallBefore = 0.0;
        bool passed = false;
        IReadOnlyList<FileNode> siblings = parent.Children;
        for (int index = 0; index < siblings.Count; index++)
        {
            FileNode sibling = siblings[index];
            if (ReferenceEquals(sibling, child))
            {
                passed = true;
                continue;
            }

            double sweep = Math.Max(0L, sibling.Size) * degreesPerByte;
            bool isSmall = sweep < minSweep;
            largeTotal += isSmall ? 0.0 : sweep;
            largeBefore += isSmall || passed ? 0.0 : sweep;
            smallBefore += isSmall && !passed ? sweep : 0.0;
        }

        double childSweep = Math.Max(0L, child.Size) * degreesPerByte;
        double offset = childSweep < minSweep ? largeTotal + smallBefore : largeBefore;
        return (parentStart + offset, childSweep);
    }

    private void LayoutChildren(FileNode parent, int ring, double startAngle, double sweepAngle)
    {
        if (ring > MaxRings)
        {
            return;
        }

        double degreesPerByte = DegreesPerByte(parent, sweepAngle);
        if (degreesPerByte <= 0.0)
        {
            return;
        }

        IReadOnlyList<FileNode> children = parent.Children;
        double cursor = startAngle;
        double mergedSweep = 0.0;
        int siblingIndex = 0;
        for (int index = 0; index < children.Count; index++)
        {
            FileNode child = children[index];
            double childSweep = Math.Max(0L, child.Size) * degreesPerByte;
            if (childSweep < minSweep)
            {
                mergedSweep += childSweep;
                continue;
            }

            AddArc(new SunburstArc(child, parent, ring, cursor, childSweep, siblingIndex));
            LayoutChildren(child, ring + 1, cursor, childSweep);
            cursor += childSweep;
            siblingIndex++;
        }

        if (mergedSweep > 0.0)
        {
            AddArc(new SunburstArc(null, parent, ring, cursor, mergedSweep, siblingIndex));
        }
    }

    private void AddArc(SunburstArc arc)
    {
        arcs.Add(arc);
        rings[arc.Ring - FirstRing].Add(arc);
        if (arc.Node is not null)
        {
            arcByNode[arc.Node] = arc;
        }
    }
}
