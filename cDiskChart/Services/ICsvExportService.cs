using cDiskChart.Models;

namespace cDiskChart.Services;

/// <summary>Percent columns use the scope's scanned bytes, so free and hidden space never dilute them.</summary>
public interface ICsvExportService
{
    void Export(FileNode root, string filePath);

    /// <summary>Filtered rows are measured against the folder being viewed, not the scan root.</summary>
    void Export(FileNode scope, IEnumerable<FileNode> nodes, string filePath);
}
