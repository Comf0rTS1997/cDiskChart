using cDiskChart.Models;
using cDiskChart.Mvvm;

namespace cDiskChart.ViewModels;

/// <summary>Bundles node and actions so one context menu template serves list rows and chart slices.</summary>
public class NodeItemViewModel : MvvmObservableObject
{
    public NodeItemViewModel(FileNode node, NodeActionsViewModel actions)
    {
        Node = node;
        Actions = actions;
    }

    public FileNode Node { get; }

    public NodeActionsViewModel Actions { get; }

    public string Name => Node.Name;

    public FileCategory Category => Node.Category;

    public bool IsDirectory => Node.IsDirectory;

    public bool IsSynthetic => Node.IsSynthetic;

    public bool AccessDenied => Node.AccessDenied;

    public bool IsCloudOnly => Node.IsCloudOnly;

    public bool IsHardLinkDuplicate => Node.IsHardLinkDuplicate;
}
