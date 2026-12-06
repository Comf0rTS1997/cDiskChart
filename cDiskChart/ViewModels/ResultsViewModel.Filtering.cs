using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Split out so filtering, which runs partly in the background, stays apart from navigation.</summary>
public sealed partial class ResultsViewModel
{
    private void ToggleCategory(ResultsLegendItemViewModel chip)
    {
        categoryFilter = categoryFilter == chip.Category ? null : chip.Category;
        OnPropertyChanged(nameof(CategoryFilter));
        NotifyFilterChanged();
        RebuildLegend();
        RebuildItems();
    }

    private void ClearFilters()
    {
        ResetFilterState();
        RebuildLegend();
        RebuildItems();
    }

    private void ResetFilterState()
    {
        searchTimer.Stop();
        searchText = string.Empty;
        appliedSearchText = null;
        categoryFilter = null;
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(AppliedSearchText));
        OnPropertyChanged(nameof(CategoryFilter));
        NotifyFilterChanged();
    }

    private void NotifyFilterChanged()
    {
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(LegendTitle));
        OnPropertyChanged(nameof(ExportLabel));
        OnPropertyChanged(nameof(ExportDescription));
    }

    private void OnSearchTimerTick(object? sender, EventArgs e)
    {
        ApplySearchText();
    }

    /// <summary>Internal so tests can skip the debounce timer, which needs a running dispatcher.</summary>
    internal void ApplySearchText()
    {
        searchTimer.Stop();
        var trimmed = searchText.Trim();
        var applied = trimmed.Length == 0 ? null : trimmed;
        if (applied == appliedSearchText)
        {
            return;
        }

        appliedSearchText = applied;
        OnPropertyChanged(nameof(AppliedSearchText));
        NotifyFilterChanged();
        RebuildItems();
    }

    private void RebuildLegend()
    {
        var totals = new Dictionary<FileCategory, long>(categoryTotals);

        // The active chip must stay visible so the filter can always be switched off again.
        if (categoryFilter is { } active)
        {
            totals.TryAdd(active, 0);
        }

        Legend = totals
            .Where(pair => pair.Value > 0 || pair.Key == categoryFilter)
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new ResultsLegendItemViewModel(pair.Key, pair.Value, pair.Key == categoryFilter, IsGrowth))
            .ToList();
    }

    /// <summary>Runs on the pool because one folder can hold millions of files.</summary>
    private async Task LoadCategoryTotalsAsync(FileNode folder)
    {
        legendCancellation?.Cancel();
        using var cancellation = new CancellationTokenSource();
        legendCancellation = cancellation;
        var token = cancellation.Token;
        var totals = await deleter.ReadTreeAsync(() => ResultsTreeQueries.SumByCategory(folder, token));
        if (legendCancellation == cancellation)
        {
            legendCancellation = null;
        }

        // A cancelled load returns null; whoever cancelled it refreshes the view and starts a new one.
        if (totals is null || token.IsCancellationRequested)
        {
            return;
        }

        categoryTotalsCache[folder] = totals;
        if (folder != currentNode)
        {
            return;
        }

        categoryTotals = totals;
        RebuildLegend();
    }

    private void RebuildItems()
    {
        CancelSearch();
        if (!IsFiltered)
        {
            ShowRows(currentNode.Children);
            return;
        }

        searchTask = SearchMatchesAsync();
        searchTask.FireAndSurface();
    }

    private void CancelSearch()
    {
        searchCancellation?.Cancel();
        searchCancellation = null;
    }

    /// <summary>Readers must stop before a delete because FileNode is not thread-safe.</summary>
    private void CancelTreeReads()
    {
        CancelSearch();
        legendCancellation?.Cancel();
        legendCancellation = null;
    }

    private async Task SearchMatchesAsync()
    {
        using var cancellation = new CancellationTokenSource();
        searchCancellation = cancellation;
        var folder = currentNode;
        var matcher = CreateMatcher();
        var token = cancellation.Token;
        ListTitle = ResultsText.SearchingTitle;
        var matches = await deleter.ReadTreeAsync(() => ResultsTreeQueries.FindLargest(folder, matcher, MaxFilteredItems, token));
        if (searchCancellation == cancellation)
        {
            searchCancellation = null;
        }

        // A cancelled search returns null; the keystroke, navigation or delete that cancelled it rebuilds the rows.
        if (matches is null || token.IsCancellationRequested)
        {
            return;
        }

        ShowRows(matches);
    }

    /// <summary>Snapshots the filter so a background walk never reads fields the UI thread changes.</summary>
    private Func<FileNode, bool> CreateMatcher()
    {
        var category = categoryFilter;
        var search = appliedSearchText;
        return node =>
        {
            if (category is { } wanted && (node.IsDirectory || node.Category != wanted))
            {
                return false;
            }

            return search is null || node.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
        };
    }

    private void ShowRows(IReadOnlyList<FileNode> nodes)
    {
        var filtered = IsFiltered;
        rowLookup.Clear();
        var rows = new List<ResultsItemViewModel>(nodes.Count);
        foreach (var node in nodes)
        {
            var row = new ResultsItemViewModel(node, currentNode, Actions, filtered, IsGrowth);
            rows.Add(row);
            rowLookup[node] = row;
        }

        Items = rows;
        SetRowHovered(hoveredNode, true);
        SelectedItem = selectedNode is not null && rowLookup.TryGetValue(selectedNode, out var selectedRow) ? selectedRow : null;
        UpdateListHeader(rows.Count);
        UpdateInfo();
    }

    private void UpdateListHeader(int rowCount)
    {
        OnPropertyChanged(nameof(ExportDescription));
        if (!IsFiltered)
        {
            ListTitle = currentNode.Name;
            var format = IsGrowth ? ResultsText.GrowthChildrenSubtitleFormat : ResultsText.ChildrenSubtitleFormat;
            ListSubtitle = string.Format(CultureInfo.CurrentCulture, format, SizeFormatter.Format(currentNode.Size), rowCount);
            return;
        }

        ListTitle = string.Format(CultureInfo.CurrentCulture, ResultsText.FilteredTitleFormat, rowCount);
        ListSubtitle = DescribeFilter();
    }

    private string DescribeFilter()
    {
        var parts = new List<string>();
        if (appliedSearchText is not null)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, ResultsText.FilteredSearchSubtitleFormat, appliedSearchText));
        }

        if (categoryFilter is { } category)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, ResultsText.FilteredCategorySubtitleFormat, FileCategoryInfo.GetDisplayName(category)));
        }

        return string.Join(ResultsText.SubtitleSeparator, parts);
    }
}
