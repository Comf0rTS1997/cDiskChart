using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Totals cover the current folder, so the legend changes as the user drills in.</summary>
public sealed class ResultsLegendItemViewModel
{
    public ResultsLegendItemViewModel(FileCategory category, long total, bool isActive)
        : this(category, total, isActive, false)
    {
    }

    public ResultsLegendItemViewModel(FileCategory category, long total, bool isActive, bool isGrowth)
    {
        Category = category;
        Total = total;
        IsActive = isActive;
        Name = FileCategoryInfo.GetDisplayName(category);
        var size = SizeFormatter.Format(total);
        TotalText = isGrowth ? string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthSizeFormat, size) : size;
    }

    public FileCategory Category { get; }

    public string Name { get; }

    public long Total { get; }

    public string TotalText { get; }

    public bool IsActive { get; }
}
