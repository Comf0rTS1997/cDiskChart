using cDiskChart.Models;

namespace cDiskChart.ViewModels;

/// <summary>One walk yields both figures, so neither a fresh scan nor a deleted subtree is walked twice.</summary>
public sealed record ResultsTreeSummary(IReadOnlyDictionary<FileCategory, long> CategoryTotals, long DeniedCount)
{
    public static ResultsTreeSummary Compute(FileNode node)
    {
        var totals = new Dictionary<FileCategory, long>();
        long denied = 0;
        ResultsTreeQueries.VisitSubtree(node, visited =>
        {
            ResultsTreeQueries.AddFileSize(totals, visited);
            if (visited.AccessDenied)
            {
                denied++;
            }
        });

        return new ResultsTreeSummary(totals, denied);
    }
}
