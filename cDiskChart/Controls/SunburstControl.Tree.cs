using System.Windows.Threading;
using cDiskChart.Models;

namespace cDiskChart.Controls;

public sealed partial class SunburstControl
{
    private const int MatchSliceNodes = 20000;

    private readonly SunburstMatchTracker matchTracker = new();

    // The whole tree is watched because a delete outside Root still changes what Root's ancestors look like later.
    private void SubscribeTree()
    {
        FileNode? root = Root;
        FileNode? top = root is null ? null : SunburstTree.FindTop(root);
        if (ReferenceEquals(subscribedTop, top))
        {
            return;
        }

        UnsubscribeTree();
        if (top is null)
        {
            return;
        }

        top.SubtreeChanged += OnTreeChanged;
        subscribedTop = top;
    }

    private void UnsubscribeTree()
    {
        if (subscribedTop is null)
        {
            return;
        }

        subscribedTop.SubtreeChanged -= OnTreeChanged;
        subscribedTop = null;
    }

    private void OnTreeChanged(FileNode changed)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action<FileNode>(OnTreeChanged), changed);
            return;
        }

        categoryCache.Invalidate(changed);
        InvalidateMatches(changed);
        // A detached Root becomes its own top, so the subscription has to follow it.
        SubscribeTree();
        FileNode? root = Root;
        if (root is null || isRebuildPending || !SunburstTree.IsWithin(changed, root))
        {
            return;
        }

        // Deleting many collector items raises one event per item, so rebuilds are coalesced into one.
        isRebuildPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ProcessPendingRebuild));
    }

    private void ProcessPendingRebuild()
    {
        isRebuildPending = false;
        RebuildScene(true);
    }

    private void OnFilterChanged()
    {
        RefreshMatches();
        SunburstFilter filter = CurrentFilter();
        // While a new walk runs the old dimming stays, so switching filters never flashes the wheel undimmed.
        if (filter.IsActive && matchTracker.Usable(filter, Root) is null)
        {
            return;
        }

        ApplySceneStyles();
        RenderBase();
    }

    private void RefreshMatches()
    {
        SunburstMatchIndex? walk = matchTracker.Refresh(CurrentFilter(), Root);
        if (walk is not null)
        {
            ScheduleMatchStep(walk);
        }
    }

    private void InvalidateMatches(FileNode changed)
    {
        matchTracker.Invalidate(changed);
        RefreshMatches();
    }

    private void CancelMatchWalk()
    {
        matchTracker.Cancel();
    }

    private void ScheduleMatchStep(SunburstMatchIndex walk)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => AdvanceMatchWalk(walk)));
    }

    private void AdvanceMatchWalk(SunburstMatchIndex walk)
    {
        SunburstMatchProgress progress = matchTracker.Advance(walk, MatchSliceNodes, CurrentFilter(), Root);
        if (progress == SunburstMatchProgress.Pending)
        {
            ScheduleMatchStep(walk);
            return;
        }

        // A dropped walk may have been the only one; an unloaded control restarts walks when it loads again.
        if (progress == SunburstMatchProgress.Cancelled)
        {
            if (IsLoaded)
            {
                RefreshMatches();
            }

            return;
        }

        ApplySceneStyles();
        RenderBase();
    }
}
