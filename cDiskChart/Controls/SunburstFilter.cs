using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Trims once so equal criteria can reuse a finished match walk.</summary>
public sealed class SunburstFilter
{
    private readonly FileCategory? category;

    private readonly string searchTerm;

    public SunburstFilter(FileCategory? category, string? searchText)
    {
        this.category = category;
        searchTerm = searchText?.Trim() ?? string.Empty;
    }

    public bool IsActive => category.HasValue || searchTerm.Length > 0;

    /// <summary>Checks only the node itself so the match index visits each node once.</summary>
    public bool Matches(FileNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (category.HasValue && node.Category != category.Value)
        {
            return false;
        }

        return MatchesSearch(node);
    }

    /// <summary>Lets a directory coloured by its dominant category count as that category.</summary>
    public bool MatchesDominant(FileNode directory, FileCategory dominant)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return category.HasValue && dominant == category.Value && MatchesSearch(directory);
    }

    public bool HasSameCriteria(SunburstFilter other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return category == other.category && string.Equals(searchTerm, other.searchTerm, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lights any arc with a match below it, so matches deeper than MaxRings stay findable.</summary>
    public bool IsDimmed(SunburstArc arc, SunburstMatchIndex matches, SunburstLayout layout)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(layout);
        if (!IsActive)
        {
            return false;
        }

        if (arc.Node is not null)
        {
            return !matches.SubtreeMatches(arc.Node);
        }

        return !AnyMergedChildMatches(arc.Parent, matches, layout);
    }

    private static bool AnyMergedChildMatches(FileNode parent, SunburstMatchIndex matches, SunburstLayout layout)
    {
        // A parent with no match anywhere below it rules out every merged child without scanning them.
        if (!matches.SubtreeMatches(parent))
        {
            return false;
        }

        IReadOnlyList<FileNode> children = parent.Children;
        for (int index = 0; index < children.Count; index++)
        {
            FileNode child = children[index];
            if (layout.FindArc(child) is null && matches.SubtreeMatches(child))
            {
                return true;
            }
        }

        return false;
    }

    private bool MatchesSearch(FileNode node)
    {
        return searchTerm.Length == 0 || node.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase);
    }
}
