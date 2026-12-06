using cDiskChart.Models;

namespace cDiskChart.Controls;

internal enum SunburstMatchProgress
{
    Cancelled,
    Pending,
    Adopted,
}

/// <summary>Guards walk adoption so a stale walk can never replace current results.</summary>
internal sealed class SunburstMatchTracker
{
    private SunburstMatchIndex? matches;

    private bool areMatchesStale;

    public SunburstMatchIndex? Walk { get; private set; }

    /// <summary>Returns the walk to schedule so the control owns all dispatcher work.</summary>
    public SunburstMatchIndex? Refresh(SunburstFilter filter, FileNode? root)
    {
        if (!filter.IsActive || root is null)
        {
            Walk = null;
            matches = null;
            return null;
        }

        if (Walk is not null && Fits(Walk, filter, root))
        {
            return null;
        }

        if (matches is not null && !areMatchesStale && Fits(matches, filter, root))
        {
            // A walk for criteria that are no longer current must not be adopted later.
            Walk = null;
            return null;
        }

        Walk = new SunburstMatchIndex(root, filter);
        return Walk;
    }

    public void Invalidate(FileNode changed)
    {
        if (Walk is not null && Walk.Covers(changed))
        {
            Walk = null;
        }

        if (matches is not null && matches.Covers(changed))
        {
            areMatchesStale = true;
        }
    }

    public void Cancel()
    {
        Walk = null;
    }

    /// <summary>Adopts a walk only if it still fits, so a quick filter change can't lose dimming.</summary>
    public SunburstMatchProgress Advance(SunburstMatchIndex walk, int maxNodes, SunburstFilter filter, FileNode? root)
    {
        if (!ReferenceEquals(walk, Walk))
        {
            return SunburstMatchProgress.Cancelled;
        }

        if (!walk.Advance(maxNodes))
        {
            return SunburstMatchProgress.Pending;
        }

        Walk = null;
        if (root is null || !Fits(walk, filter, root))
        {
            return SunburstMatchProgress.Cancelled;
        }

        matches = walk;
        areMatchesStale = false;
        return SunburstMatchProgress.Adopted;
    }

    public SunburstMatchIndex? Usable(SunburstFilter filter, FileNode? root)
    {
        return matches is not null && root is not null && Fits(matches, filter, root) ? matches : null;
    }

    /// <summary>Only proven matches stay lit until a walk ends, so navigation never flashes undimmed.</summary>
    public SunburstMatchIndex? ForStyling(SunburstFilter filter, FileNode? root)
    {
        if (!filter.IsActive)
        {
            return null;
        }

        SunburstMatchIndex? usable = Usable(filter, root);
        if (usable is not null)
        {
            return usable;
        }

        if (Walk is not null && Walk.Filter.HasSameCriteria(filter))
        {
            return Walk;
        }

        return matches is not null && matches.Filter.HasSameCriteria(filter) ? matches : null;
    }

    private static bool Fits(SunburstMatchIndex index, SunburstFilter filter, FileNode root)
    {
        return index.Filter.HasSameCriteria(filter) && index.Covers(root);
    }
}
