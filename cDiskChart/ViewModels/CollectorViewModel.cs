using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Entries never overlap, so the reclaimable total is exact.</summary>
public sealed class CollectorViewModel : MvvmObservableObject, IDisposable
{
    private const string EmptySummary = "Drag items here, press Delete, or use \"Add to Collector\"";
    private const string SummaryFormat = "{0:N0} item(s) · {1} reclaimable";

    private readonly NodeDeleter deleter;
    private readonly ObservableCollection<CollectorItemViewModel> items = new();
    private readonly HashSet<FileNode> collected = new();
    private IReadOnlyList<FileNode> nodes = Array.Empty<FileNode>();

    public CollectorViewModel(NodeDeleter deleter)
    {
        this.deleter = deleter;
        deleter.DetachCompleted += OnDetachCompleted;
        Items = new ReadOnlyObservableCollection<CollectorItemViewModel>(items);
        AddCommand = new MvvmRelayCommand<FileNode>(Add, CanAdd);
        RemoveCommand = new MvvmRelayCommand<CollectorItemViewModel>(Remove);
        ClearCommand = new MvvmRelayCommand(Clear, () => items.Count > 0);
        DeleteAllCommand = new MvvmAsyncCommand(DeleteAllAsync, () => items.Count > 0 && !deleter.IsBusy);
    }

    public ReadOnlyObservableCollection<CollectorItemViewModel> Items { get; }

    /// <summary>Replaced on every change so the chart's collector outline refreshes.</summary>
    public IReadOnlyList<FileNode> Nodes
    {
        get => nodes;
        private set => SetProperty(ref nodes, value, nameof(Nodes));
    }

    public bool HasItems => items.Count > 0;

    public long TotalSize { get; private set; }

    public string TotalText => SizeFormatter.Format(TotalSize);

    public string SummaryText => HasItems
        ? string.Format(CultureInfo.CurrentCulture, SummaryFormat, items.Count, TotalText)
        : EmptySummary;

    public ICommand AddCommand { get; }

    public ICommand RemoveCommand { get; }

    public ICommand ClearCommand { get; }

    public ICommand DeleteAllCommand { get; }

    public bool CanAdd(FileNode node)
    {
        if (!deleter.IsActionable(node))
        {
            return false;
        }

        return !collected.Contains(node) && !NodeSelection.HasAncestorIn(node, collected);
    }

    public void Add(FileNode node)
    {
        if (!CanAdd(node))
        {
            return;
        }

        // A collected folder already covers its descendants.
        foreach (var covered in items.Where(item => NodeSelection.IsAncestorOf(node, item.Node)).ToList())
        {
            items.Remove(covered);
        }

        items.Add(new CollectorItemViewModel(node));
        Update();
    }

    public void Dispose()
    {
        deleter.DetachCompleted -= OnDetachCompleted;
    }

    private void Remove(CollectorItemViewModel item)
    {
        items.Remove(item);
        Update();
    }

    private void Clear()
    {
        items.Clear();
        Update();
    }

    private Task DeleteAllAsync()
    {
        return deleter.DeleteAsync(nodes);
    }

    private void OnDetachCompleted(IReadOnlyList<NodeRemoval> removed)
    {
        // Items inside a deleted folder are detached with it, so they no longer reach the scan root.
        foreach (var stale in items.Where(item => !deleter.IsActionable(item.Node)).ToList())
        {
            items.Remove(stale);
        }

        foreach (var item in items)
        {
            item.Refresh();
        }

        Update();
    }

    private void Update()
    {
        Nodes = items.Select(item => item.Node).ToArray();
        collected.Clear();
        collected.UnionWith(nodes);
        TotalSize = nodes.Sum(node => node.Size);
        OnPropertyChanged(nameof(TotalSize));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasItems));

        // Drops and context-menu adds are not input events, so command states must be re-queried explicitly.
        CommandManager.InvalidateRequerySuggested();
    }
}
