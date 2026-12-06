using System.IO;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;

namespace cDiskChart.ViewModels;

/// <summary>Split out so navigation and tree-change handling read apart from filtering.</summary>
public sealed partial class ResultsViewModel
{
    private bool CanNavigateTo(FileNode node)
    {
        return node.IsDirectory && node != currentNode && IsAttached(node);
    }

    private void NavigateTo(FileNode node)
    {
        if (!CanNavigateTo(node))
        {
            return;
        }

        navigation.Record(currentNode);
        SetCurrentNode(node);
    }

    private void NavigateUp()
    {
        var leaving = currentNode;
        if (leaving.Parent is null)
        {
            return;
        }

        NavigateTo(leaving.Parent);

        // Keeps the folder we came from highlighted, so going up never loses the user's place.
        SelectedNode = leaving;
    }

    private void GoBack()
    {
        if (!navigation.CanGoBack)
        {
            return;
        }

        SetCurrentNode(navigation.GoBack(currentNode));
    }

    private void GoForward()
    {
        if (!navigation.CanGoForward)
        {
            return;
        }

        SetCurrentNode(navigation.GoForward(currentNode));
    }

    private void OpenItem(ResultsItemViewModel row)
    {
        var node = row.Node;
        if (!IsFiltered)
        {
            NavigateTo(node);
            return;
        }

        // Opening a search hit leaves search mode and shows the hit, file or folder, as a row inside its parent.
        var parent = node.Parent;
        ResetFilterState();
        if (parent is not null && CanNavigateTo(parent))
        {
            navigation.Record(currentNode);
            SetCurrentNode(parent);
        }
        else
        {
            RebuildLegend();
            RebuildItems();
        }

        SelectedNode = node;
    }

    private void SetCurrentNode(FileNode node)
    {
        currentNode = node;
        OnPropertyChanged(nameof(CurrentNode));
        ClearSelectionOutside(node);
        RefreshView();
    }

    // Del, Shift+Del and the info line act on the selection, so it must never point outside the folder being viewed.
    private void ClearSelectionOutside(FileNode folder)
    {
        if (selectedNode is not null && !NodeSelection.IsAncestorOf(folder, selectedNode))
        {
            SelectedNode = null;
        }

        if (hoveredNode is not null && !NodeSelection.IsAncestorOf(folder, hoveredNode))
        {
            HoveredNode = null;
        }
    }

    private void OnDetachCompleted(IReadOnlyList<NodeRemoval> removed)
    {
        // Nothing left the tree, but DetachPending cancelled any running search or legend load, so both restart.
        if (removed.Count == 0)
        {
            RefreshView();
            return;
        }

        ApplyRemovalsToCounts(removed);
        if (!IsAttached(currentNode))
        {
            // The breadcrumbs still hold the old path, so the deepest surviving segment is the nearest live ancestor.
            currentNode = breadcrumbs.Select(crumb => crumb.Node).LastOrDefault(IsAttached) ?? Root;
            OnPropertyChanged(nameof(CurrentNode));
        }

        navigation.Prune(IsAttached, currentNode);
        ClearSelectionOutside(currentNode);
        RefreshView();
        if (ResultsStore.IsDriveRoot(Root.FullPath))
        {
            driveSpaceTask = RefreshDriveSpaceAsync();
            driveSpaceTask.FireAndSurface();
        }
    }

    private static bool IsSamePath(string left, string right)
    {
        return string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.OrdinalIgnoreCase);
    }

    // Deleted bytes become free space, so the Free and Hidden slices are re-measured instead of rescanning.
    private async Task RefreshDriveSpaceAsync()
    {
        var drives = await Task.Run(driveService.GetDrives);
        var drive = drives.FirstOrDefault(entry => IsSamePath(entry.Root, Root.FullPath));
        if (drive is null)
        {
            return;
        }

        await deleter.WriteTreeAsync(() => ApplyDriveSpace(drive.Total, drive.Free));
    }

    private void ApplyDriveSpace(long totalBytes, long freeBytes)
    {
        DriveSpaceInfo.Refresh(Root, totalBytes, freeBytes);
        if (!categoryTotalsCache.TryGetValue(Root, out var cached))
        {
            return;
        }

        // Synthetic space only ever hangs under the root, so only the root's cached totals change.
        var totals = new Dictionary<FileCategory, long>(cached);
        totals.Remove(FileCategory.FreeSpace);
        totals.Remove(FileCategory.Hidden);
        foreach (var synthetic in Root.Children.Where(child => child.IsSynthetic))
        {
            totals[synthetic.Category] = synthetic.Size;
        }

        categoryTotalsCache[Root] = totals;
    }

    // Only the detached subtrees are walked, so a delete never re-walks the whole tree on the UI thread.
    private void ApplyRemovalsToCounts(IReadOnlyList<NodeRemoval> removed)
    {
        // Siblings are summed first, so a partly deleted folder updates each cached ancestor once, not once per file.
        foreach (var siblings in removed.GroupBy(removal => removal.FormerParent))
        {
            var removedTotals = new Dictionary<FileCategory, long>();
            foreach (var removal in siblings)
            {
                var removedSummary = ResultsTreeSummary.Compute(removal.Node);
                deniedCount -= removedSummary.DeniedCount;
                AddTotals(removedTotals, removedSummary.CategoryTotals);
            }

            for (var folder = siblings.Key; folder is not null; folder = folder.Parent)
            {
                if (categoryTotalsCache.TryGetValue(folder, out var cached))
                {
                    categoryTotalsCache[folder] = Subtract(cached, removedTotals);
                }
            }
        }

        foreach (var stale in categoryTotalsCache.Keys.Where(folder => !IsAttached(folder)).ToList())
        {
            categoryTotalsCache.Remove(stale);
        }

        // A surviving hard link can take over deleted bytes, so totals that no longer match are recomputed.
        foreach (var drifted in categoryTotalsCache.Where(pair => pair.Value.Values.Sum() != pair.Key.Size).Select(pair => pair.Key).ToList())
        {
            categoryTotalsCache.Remove(drifted);
        }
    }

    private static void AddTotals(Dictionary<FileCategory, long> totals, IReadOnlyDictionary<FileCategory, long> added)
    {
        foreach (var (category, size) in added)
        {
            totals[category] = totals.GetValueOrDefault(category) + size;
        }
    }

    private static Dictionary<FileCategory, long> Subtract(IReadOnlyDictionary<FileCategory, long> totals, IReadOnlyDictionary<FileCategory, long> removed)
    {
        var result = new Dictionary<FileCategory, long>(totals);
        foreach (var (category, size) in removed)
        {
            result[category] = result.GetValueOrDefault(category) - size;
        }

        return result;
    }

    private void RefreshView()
    {
        var isCached = categoryTotalsCache.TryGetValue(currentNode, out var totals);
        categoryTotals = totals ?? new Dictionary<FileCategory, long>();
        RebuildBreadcrumbs();
        RebuildLegend();
        RebuildItems();
        UpdateStatus();
        if (isCached)
        {
            return;
        }

        // Started last, so its result can never be overwritten by the synchronous rebuild above.
        legendTask = LoadCategoryTotalsAsync(currentNode);
        legendTask.FireAndSurface();
    }

    private void RebuildBreadcrumbs()
    {
        var path = new List<ResultsBreadcrumbItem>();
        for (var node = currentNode; node is not null; node = node.Parent)
        {
            path.Add(new ResultsBreadcrumbItem(node, node == currentNode));
        }

        path.Reverse();
        Breadcrumbs = path;
    }
}
