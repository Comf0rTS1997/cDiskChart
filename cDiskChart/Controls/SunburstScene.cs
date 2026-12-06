using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Buckets arcs by style so drawing costs one geometry per style, not per arc.</summary>
internal sealed class SunburstScene
{
    private SunburstStyleGroup[] groups = [];

    private SunburstColorizer? colorizer;

    public SunburstScene(SunburstLayout layout)
    {
        Layout = layout;
    }

    public SunburstLayout Layout { get; }

    public IReadOnlyList<SunburstStyleGroup> Groups => groups;

    public void ApplyStyles(SunburstPalette palette, SunburstStyleContext context)
    {
        var current = new SunburstColorizer(context.ColorMode, Layout, context.CategoryCache);
        IReadOnlyList<SunburstArc> arcs = Layout.Arcs;
        var members = new Dictionary<int, List<int>>();
        for (int index = 0; index < arcs.Count; index++)
        {
            SunburstArc arc = arcs[index];
            // Blank arcs join no style group, so no render path can paint them.
            if (arc.IsBlank)
            {
                continue;
            }

            int styleId = palette.GetStyleId(current.CreateKey(arc, IsDimmed(arc, context, current)));
            if (!members.TryGetValue(styleId, out List<int>? indices))
            {
                indices = [];
                members.Add(styleId, indices);
            }

            indices.Add(index);
        }

        colorizer = current;
        groups = members.Select(pair => new SunburstStyleGroup(pair.Key, pair.Value.ToArray())).ToArray();
    }

    public int GetStyleId(SunburstPalette palette, SunburstArc arc, bool dimmed)
    {
        if (colorizer is null)
        {
            throw new InvalidOperationException("Styles must be applied before an arc style is requested.");
        }

        return palette.GetStyleId(colorizer.CreateKey(arc, dimmed));
    }

    private bool IsDimmed(SunburstArc arc, SunburstStyleContext context, SunburstColorizer current)
    {
        if (context.Matches is null || !context.Filter.IsActive)
        {
            return false;
        }

        if (arc.Node is { } node
            && current.TryGetDominantCategory(node, arc.Ring, out FileCategory dominant)
            && context.Filter.MatchesDominant(node, dominant))
        {
            return false;
        }

        return context.Filter.IsDimmed(arc, context.Matches, Layout);
    }
}
