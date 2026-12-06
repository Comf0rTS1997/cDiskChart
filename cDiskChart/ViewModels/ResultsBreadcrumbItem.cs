using cDiskChart.Models;

namespace cDiskChart.ViewModels;

public sealed class ResultsBreadcrumbItem
{
    public ResultsBreadcrumbItem(FileNode node, bool isCurrent)
    {
        Node = node;
        IsCurrent = isCurrent;
    }

    public FileNode Node { get; }

    public string Name => Node.Name;

    public bool IsCurrent { get; }

    public bool IsFirst => Node.Parent is null;
}
