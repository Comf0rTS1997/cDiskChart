using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

public sealed class CollectorItemViewModel : MvvmObservableObject
{
    public CollectorItemViewModel(FileNode node)
    {
        Node = node;
        FullPath = node.FullPath;
    }

    public FileNode Node { get; }

    public string Name => Node.Name;

    public string FullPath { get; }

    public FileCategory Category => Node.Category;

    public string SizeText => SizeFormatter.Format(Node.Size);

    /// <summary>Re-reads the size after a delete elsewhere shrank this subtree.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(SizeText));
    }
}
