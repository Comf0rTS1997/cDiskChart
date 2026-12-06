namespace cDiskChart.ViewModels;

/// <summary>Kept together so user-facing wording is easy to review and change.</summary>
internal static class ResultsText
{
    public const string InfoFormat = "{0}   ·   {1}   ·   {2:N0} file(s)   ·   {3:P1} of this view";
    public const string StatusFormat = "{0}   ·   {1} in {2:N0} files   ·   scanned in {3:0.0} s";
    public const string SavedStatusFormat = "{0}   ·   {1} in {2:N0} files   ·   saved scan from {3:g}";
    public const string SkippedFormat = "   ·   {0:N0} folder(s) skipped (access denied)";
    public const string ChildrenSubtitleFormat = "{0}   ·   {1:N0} item(s)";
    public const string FilteredTitleFormat = "{0:N0} largest match(es)";
    public const string FilteredSearchSubtitleFormat = "Name contains \"{0}\"";
    public const string FilteredCategorySubtitleFormat = "Only {0}";
    public const string SubtitleSeparator = "   ·   ";
    public const string LegendTitle = "File types";
    public const string LegendTitleFilteredFormat = "File types · {0}";
    public const string SearchingTitle = "Searching…";
    public const string ExportFolderLabel = "Export folder";
    public const string ExportMatchesLabel = "Export matches";
    public const string ExportFolderDescriptionFormat = "Export \"{0}\" and everything inside it to CSV (Ctrl+E)";
    public const string ExportMatchesDescriptionFormat = "Export every item below \"{0}\" that matches the current filter ({1}) to CSV, without their contents (Ctrl+E)";
    public const string ExportFolderSubjectFormat = "\"{0}\" with all its contents";
    public const string ExportMatchesSubjectFormat = "{0:N0} matching item(s) from \"{1}\"";
    public const string ExportFolderFileFormat = "{0} - disk usage.csv";
    public const string ExportMatchesFileFormat = "{0} - matches.csv";
    public const string GrowthSizeFormat = "+{0}";
    public const string GrowthFileCountFormat = "{0:N0} new or grown file(s)";
    public const string GrowthInfoFormat = "{0}   ·   +{1}   ·   {2:N0} new or grown file(s)   ·   {3:P1} of this view's growth";
    public const string GrowthStatusFormat = "{0}   ·   +{1} in {2:N0} new or grown file(s) since {3:g}";
    public const string GrowthChildrenSubtitleFormat = "+{0}   ·   {1:N0} item(s)";
    public const string GrowthEmptyFormat = "Nothing grew since the last scan on {0:g}.";
    public const string ExportFolderGrowthFileFormat = "{0} - disk usage growth.csv";
    public const string ExportMatchesGrowthFileFormat = "{0} - matches growth.csv";
    public const string ExportFolderGrowthDescriptionFormat = "Export the +{1} that grew in \"{0}\" since the last scan to CSV (Ctrl+E)";
    public const string ExportMatchesGrowthDescriptionFormat = "Export every item below \"{0}\" that grew and matches the current filter ({1}) to CSV, without their contents (Ctrl+E)";
    public const string GrowthSizePrefix = "+";
}
