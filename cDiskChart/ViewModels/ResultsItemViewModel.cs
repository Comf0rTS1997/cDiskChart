using System.Globalization;
using System.IO;
using cDiskChart.Models;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Fractions are relative to the folder being viewed, so bars stay readable deep in the tree.</summary>
public sealed class ResultsItemViewModel : NodeItemViewModel
{
    private const string PercentFormat = "0.0 '%'";
    private const string FileCountFormat = "{0:N0} file(s)";
    private const string DeniedText = "Access denied - contents skipped";
    private const string SyntheticText = "Not part of the scanned files";
    private const string CloudOnlyText = "Online-only cloud file - not stored on this disk";
    private const string HardLinkText = "Hard link - size counted elsewhere";
    private const string ModifiedFormat = "Modified {0:d}";
    private const string LocationFormat = "in {0}";
    private const double PercentScale = 100.0;

    private bool isHovered;

    public ResultsItemViewModel(FileNode node, FileNode context, NodeActionsViewModel actions, bool showLocation)
        : this(node, context, actions, showLocation, false)
    {
    }

    public ResultsItemViewModel(FileNode node, FileNode context, NodeActionsViewModel actions, bool showLocation, bool isGrowth)
        : base(node, actions)
    {
        Fraction = context.Size == 0 ? 0.0 : (double)node.Size / context.Size;
        var size = SizeFormatter.Format(node.Size);
        SizeText = isGrowth ? string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthSizeFormat, size) : size;
        PercentText = (Fraction * PercentScale).ToString(PercentFormat, CultureInfo.CurrentCulture);
        DetailText = BuildDetail(node, context, showLocation, isGrowth);
    }

    public double Fraction { get; }

    public string SizeText { get; }

    public string PercentText { get; }

    public string DetailText { get; }

    /// <summary>Set from the chart too, so hovering a slice highlights its row.</summary>
    public bool IsHovered
    {
        get => isHovered;
        set => SetProperty(ref isHovered, value, nameof(IsHovered));
    }

    private static string BuildDetail(FileNode node, FileNode context, bool showLocation, bool isGrowth)
    {
        var status = DescribeStatus(node);
        if (status is not null)
        {
            return status;
        }

        if (showLocation && node.Parent is not null && node.Parent != context)
        {
            var location = Path.GetRelativePath(context.FullPath, node.Parent.FullPath);
            return string.Format(CultureInfo.CurrentCulture, LocationFormat, location);
        }

        if (node.IsDirectory)
        {
            return string.Format(CultureInfo.CurrentCulture, isGrowth ? ResultsText.GrowthFileCountFormat : FileCountFormat, node.FileCount);
        }

        // The scanner reports unreadable or out-of-range timestamps as MinValue; showing 01/01/0001 would mislead.
        return node.LastModified == DateTime.MinValue
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture, ModifiedFormat, node.LastModified);
    }

    private static string? DescribeStatus(FileNode node)
    {
        if (node.IsSynthetic)
        {
            return SyntheticText;
        }

        if (node.AccessDenied)
        {
            return DeniedText;
        }

        if (node.IsCloudOnly)
        {
            return CloudOnlyText;
        }

        return node.IsHardLinkDuplicate ? HardLinkText : null;
    }
}
