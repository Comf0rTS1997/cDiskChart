using System.Globalization;
using System.IO;
using cDiskChart.Models;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Exports what the screen shows, so a filtered view exports its matches, not the folder.</summary>
public sealed partial class ResultsViewModel
{
    private const char FileNameReplacement = '_';

    public string ExportLabel => IsFiltered ? ResultsText.ExportMatchesLabel : ResultsText.ExportFolderLabel;

    public string ExportDescription
    {
        get
        {
            if (IsFiltered)
            {
                var matchesFormat = IsGrowth ? ResultsText.ExportMatchesGrowthDescriptionFormat : ResultsText.ExportMatchesDescriptionFormat;
                return string.Format(CultureInfo.CurrentCulture, matchesFormat, currentNode.Name, DescribeFilter());
            }

            return IsGrowth
                ? string.Format(CultureInfo.CurrentCulture, ResultsText.ExportFolderGrowthDescriptionFormat, currentNode.Name, SizeFormatter.Format(currentNode.Size))
                : string.Format(CultureInfo.CurrentCulture, ResultsText.ExportFolderDescriptionFormat, currentNode.Name);
        }
    }

    public string SuggestedExportFileName
    {
        get
        {
            var invalid = Path.GetInvalidFileNameChars();
            var name = string.Format(CultureInfo.CurrentCulture, GetExportFileFormat(), currentNode.Name);
            return new string(name.Select(character => invalid.Contains(character) ? FileNameReplacement : character).ToArray());
        }
    }

    /// <summary>Off the UI thread because large trees take seconds; null means a delete was running.</summary>
    public async Task<string?> ExportAsync(ICsvExportService exporter, string filePath)
    {
        // Exclusive blocks deletes; going through the read gate also makes a drive-space refresh wait for the export.
        var folder = currentNode;
        if (!IsFiltered)
        {
            var folderWritten = await deleter.RunExclusiveAsync(() => deleter.ReadTreeAsync(() => WriteFolder(exporter, folder, filePath)));
            return folderWritten ? string.Format(CultureInfo.CurrentCulture, ResultsText.ExportFolderSubjectFormat, folder.Name) : null;
        }

        var matcher = CreateMatcher();
        var matchCount = 0;
        var matchesWritten = await deleter.RunExclusiveAsync(() => deleter.ReadTreeAsync(() => matchCount = WriteMatches(exporter, folder, matcher, filePath)));
        return matchesWritten ? string.Format(CultureInfo.CurrentCulture, ResultsText.ExportMatchesSubjectFormat, matchCount, folder.Name) : null;
    }

    // Growth exports get their own name, so saving one never overwrites a usage export of the same folder.
    private string GetExportFileFormat()
    {
        if (IsGrowth)
        {
            return IsFiltered ? ResultsText.ExportMatchesGrowthFileFormat : ResultsText.ExportFolderGrowthFileFormat;
        }

        return IsFiltered ? ResultsText.ExportMatchesFileFormat : ResultsText.ExportFolderFileFormat;
    }

    private static bool WriteFolder(ICsvExportService exporter, FileNode folder, string filePath)
    {
        exporter.Export(folder, filePath);
        return true;
    }

    // Scoped to the viewed folder so the CSV percentages match the list, which is also relative to it.
    private static int WriteMatches(ICsvExportService exporter, FileNode folder, Func<FileNode, bool> matcher, string filePath)
    {
        var matches = ResultsTreeQueries.FindAll(folder, matcher);
        exporter.Export(folder, matches, filePath);
        return matches.Count;
    }
}
