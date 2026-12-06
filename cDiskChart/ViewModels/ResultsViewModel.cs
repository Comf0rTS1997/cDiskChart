using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Split into partial files because this screen coordinates chart, list, legend and search.</summary>
public sealed partial class ResultsViewModel : ScreenViewModel, IDisposable
{
    private const int MaxFilteredItems = 500;
    private const double SearchDelayMilliseconds = 250;

    private readonly NodeDeleter deleter;
    private readonly IDriveService driveService;
    private readonly ResultsNavigation navigation = new();
    private readonly DispatcherTimer searchTimer;
    private readonly Dictionary<FileNode, ResultsItemViewModel> rowLookup = new();
    private readonly Dictionary<FileNode, IReadOnlyDictionary<FileCategory, long>> categoryTotalsCache = new();
    private readonly TimeSpan scanDuration;
    private readonly DateTimeOffset? savedAt;
    private long deniedCount;
    private IReadOnlyDictionary<FileCategory, long> categoryTotals = new Dictionary<FileCategory, long>();
    private CancellationTokenSource? searchCancellation;
    private CancellationTokenSource? legendCancellation;
    private Task searchTask = Task.CompletedTask;
    private Task legendTask = Task.CompletedTask;
    private Task driveSpaceTask = Task.CompletedTask;
    private FileNode currentNode;
    private FileNode? hoveredNode;
    private FileNode? selectedNode;
    private ResultsItemViewModel? selectedItem;
    private FileCategory? categoryFilter;
    private string searchText = string.Empty;
    private string? appliedSearchText;
    private IReadOnlyList<ResultsItemViewModel> items = Array.Empty<ResultsItemViewModel>();
    private IReadOnlyList<ResultsBreadcrumbItem> breadcrumbs = Array.Empty<ResultsBreadcrumbItem>();
    private IReadOnlyList<ResultsLegendItemViewModel> legend = Array.Empty<ResultsLegendItemViewModel>();
    private string listTitle = string.Empty;
    private string listSubtitle = string.Empty;
    private string infoText = string.Empty;
    private bool colorByFileType;

    public ResultsViewModel(FileNode root, ResultsTreeSummary summary, TimeSpan scanDuration, NodeDeleter deleter, ResultsServices services)
        : this(null, null, root, summary, scanDuration, deleter, services)
    {
    }

    public ResultsViewModel(FileNode root, ResultsTreeSummary summary, TimeSpan scanDuration, NodeDeleter deleter, ResultsServices services, ResultsGrowthInfo growth)
        : this(growth, null, root, summary, scanDuration, deleter, services)
    {
    }

    /// <summary>A scan reopened from its saved snapshot has no duration, so its status says when it was taken.</summary>
    public ResultsViewModel(FileNode root, ResultsTreeSummary summary, DateTimeOffset savedAt, NodeDeleter deleter, ResultsServices services)
        : this(null, savedAt, root, summary, TimeSpan.Zero, deleter, services)
    {
    }

    // Growth and the saved time lead so this shared constructor cannot clash with a public overload's signature.
    private ResultsViewModel(ResultsGrowthInfo? growth, DateTimeOffset? savedAt, FileNode root, ResultsTreeSummary summary, TimeSpan scanDuration, NodeDeleter deleter, ResultsServices services)
    {
        Root = root;
        Growth = growth;
        currentNode = root;
        this.scanDuration = scanDuration;
        this.savedAt = savedAt;
        this.deleter = deleter;
        driveService = services.Drives;
        deniedCount = summary.DeniedCount;
        categoryTotalsCache[root] = summary.CategoryTotals;
        Collector = new CollectorViewModel(deleter);
        Actions = new NodeActionsViewModel(services.FileActions, services.Dialogs, Collector, deleter, services.OpenPathCommand, growth is null);
        deleter.DetachCompleted += OnDetachCompleted;
        deleter.DetachPending += CancelTreeReads;
        searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SearchDelayMilliseconds) };
        searchTimer.Tick += OnSearchTimerTick;

        NavigateToCommand = new MvvmRelayCommand<FileNode>(NavigateTo, CanNavigateTo);
        OpenItemCommand = new MvvmRelayCommand<ResultsItemViewModel>(OpenItem);
        NavigateUpCommand = new MvvmRelayCommand(NavigateUp, () => currentNode.Parent is not null);
        BackCommand = new MvvmRelayCommand(GoBack, () => navigation.CanGoBack);
        ForwardCommand = new MvvmRelayCommand(GoForward, () => navigation.CanGoForward);
        ToggleCategoryCommand = new MvvmRelayCommand<ResultsLegendItemViewModel>(ToggleCategory);
        ClearFiltersCommand = new MvvmRelayCommand(ClearFilters, () => IsFiltered || searchText.Length > 0);
        HoverCommand = new MvvmRelayCommand(parameter => HoveredNode = (parameter as NodeItemViewModel)?.Node, _ => true);
        ToggleColorModeCommand = new MvvmRelayCommand(() => ColorByFileType = !ColorByFileType);
        AddSelectedToCollectorCommand = new MvvmRelayCommand(
            () => Actions.AddToCollectorCommand.Execute(selectedNode),
            () => Actions.AddToCollectorCommand.CanExecute(selectedNode));
        DeleteSelectedCommand = new MvvmRelayCommand(
            () => Actions.DeleteCommand.Execute(selectedNode),
            () => Actions.DeleteCommand.CanExecute(selectedNode));
        RefreshView();
    }

    /// <summary>Focus is a view concern, so the view model only asks for it.</summary>
    public event EventHandler? SearchFocusRequested;

    public FileNode Root { get; }

    /// <summary>Null on a usage screen; set when every size is the bytes added since an earlier scan.</summary>
    public ResultsGrowthInfo? Growth { get; }

    public bool IsGrowth => Growth is not null;

    /// <summary>A growth tree is fixed once built, because deleting is off, so this never changes.</summary>
    public bool IsGrowthEmpty => IsGrowth && Root.Size == 0;

    /// <summary>Shown instead of the chart, because an empty ring would look like a failed scan.</summary>
    public string GrowthEmptyText => Growth is { } growth
        ? string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthEmptyFormat, growth.PreviousScannedAt.ToLocalTime())
        : string.Empty;

    /// <summary>Marks the chart's center size as added space on a growth screen.</summary>
    public string ChartSizePrefix => IsGrowth ? ResultsText.GrowthSizePrefix : string.Empty;

    public FileNode CurrentNode => currentNode;

    public CollectorViewModel Collector { get; }

    /// <summary>Free and hidden space are not scanned bytes, so they are left out.</summary>
    public long ScannedBytes => Root.Size - Root.Children.Where(child => child.IsSynthetic).Sum(child => child.Size);

    /// <summary>Lets tests check that the results store releases what it replaces or evicts.</summary>
    internal bool IsDisposed { get; private set; }

    public NodeActionsViewModel Actions { get; }

    public FileNode? HoveredNode
    {
        get => hoveredNode;
        set
        {
            var previous = hoveredNode;
            if (!SetProperty(ref hoveredNode, value, nameof(HoveredNode)))
            {
                return;
            }

            SetRowHovered(previous, false);
            SetRowHovered(value, true);
            UpdateInfo();
        }
    }

    public FileNode? SelectedNode
    {
        get => selectedNode;
        set
        {
            // The folder being viewed is never a selection: Del, Shift+Del and Collect would act on all of it.
            var accepted = value == currentNode ? null : value;
            if (!SetProperty(ref selectedNode, accepted, nameof(SelectedNode)))
            {
                if (accepted != value)
                {
                    OnPropertyChanged(nameof(SelectedNode));
                }

                return;
            }

            SelectedItem = accepted is not null && rowLookup.TryGetValue(accepted, out var row) ? row : null;
            UpdateInfo();
        }
    }

    public ResultsItemViewModel? SelectedItem
    {
        get => selectedItem;
        set
        {
            if (!SetProperty(ref selectedItem, value, nameof(SelectedItem)))
            {
                return;
            }

            // The list drops its selection whenever rows are rebuilt; that must not clear the chart selection.
            if (value is not null)
            {
                SelectedNode = value.Node;
            }
        }
    }

    public FileCategory? CategoryFilter => categoryFilter;

    public string SearchText
    {
        get => searchText;
        set
        {
            if (!SetProperty(ref searchText, value ?? string.Empty, nameof(SearchText)))
            {
                return;
            }

            searchTimer.Stop();
            searchTimer.Start();
        }
    }

    /// <summary>Debounced so each keystroke does not restart a whole-tree search.</summary>
    public string? AppliedSearchText => appliedSearchText;

    public bool IsFiltered => categoryFilter is not null || appliedSearchText is not null;

    /// <summary>Branch colors are the default because they make big folders easy to tell apart.</summary>
    public bool ColorByFileType
    {
        get => colorByFileType;
        private set => SetProperty(ref colorByFileType, value, nameof(ColorByFileType));
    }

    public IReadOnlyList<ResultsItemViewModel> Items
    {
        get => items;
        private set => SetProperty(ref items, value, nameof(Items));
    }

    public IReadOnlyList<ResultsBreadcrumbItem> Breadcrumbs
    {
        get => breadcrumbs;
        private set => SetProperty(ref breadcrumbs, value, nameof(Breadcrumbs));
    }

    public IReadOnlyList<ResultsLegendItemViewModel> Legend
    {
        get => legend;
        private set => SetProperty(ref legend, value, nameof(Legend));
    }

    /// <summary>Names the active file-type filter, so it shows even while the legend is collapsed.</summary>
    public string LegendTitle => categoryFilter is { } category
        ? string.Format(CultureInfo.CurrentCulture, ResultsText.LegendTitleFilteredFormat, FileCategoryInfo.GetDisplayName(category))
        : ResultsText.LegendTitle;

    public string ListTitle
    {
        get => listTitle;
        private set => SetProperty(ref listTitle, value, nameof(ListTitle));
    }

    public string ListSubtitle
    {
        get => listSubtitle;
        private set => SetProperty(ref listSubtitle, value, nameof(ListSubtitle));
    }

    /// <summary>Shown under the chart because the chart's center label only has room for name and size.</summary>
    public string InfoText
    {
        get => infoText;
        private set => SetProperty(ref infoText, value, nameof(InfoText));
    }

    /// <summary>Rescan, export and leaving stay disabled while the tree is changed or exported.</summary>
    public bool IsBusy => deleter.IsBusy;

    /// <summary>The latest background search; tests await it instead of polling.</summary>
    internal Task SearchTask => searchTask;

    /// <summary>The latest background legend load; tests await it instead of polling.</summary>
    internal Task LegendTask => legendTask;

    /// <summary>The latest free-space refresh after a delete; tests await it instead of polling.</summary>
    internal Task DriveSpaceTask => driveSpaceTask;

    public ICommand NavigateToCommand { get; }

    public ICommand OpenItemCommand { get; }

    public ICommand NavigateUpCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand ForwardCommand { get; }

    public ICommand ToggleCategoryCommand { get; }

    public ICommand ClearFiltersCommand { get; }

    public ICommand HoverCommand { get; }

    public ICommand ToggleColorModeCommand { get; }

    public ICommand AddSelectedToCollectorCommand { get; }

    public ICommand DeleteSelectedCommand { get; }

    public void RequestSearchFocus()
    {
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        IsDisposed = true;
        CancelTreeReads();
        searchTimer.Stop();
        searchTimer.Tick -= OnSearchTimerTick;
        deleter.DetachCompleted -= OnDetachCompleted;
        deleter.DetachPending -= CancelTreeReads;
        Collector.Dispose();
    }

    private bool IsAttached(FileNode node)
    {
        return NodeSelection.GetTopmost(node) == Root;
    }

    private void SetRowHovered(FileNode? node, bool hovered)
    {
        if (node is not null && rowLookup.TryGetValue(node, out var row))
        {
            row.IsHovered = hovered;
        }
    }

    private void UpdateInfo()
    {
        var node = hoveredNode ?? selectedNode ?? currentNode;
        var location = node.IsSynthetic ? node.Name : node.FullPath;
        var share = currentNode.Size == 0 ? 0.0 : (double)node.Size / currentNode.Size;
        var format = IsGrowth ? ResultsText.GrowthInfoFormat : ResultsText.InfoFormat;
        InfoText = string.Format(CultureInfo.CurrentCulture, format, location, SizeFormatter.Format(node.Size), node.FileCount, share);
    }

    private void UpdateStatus()
    {
        var status = FormatStatus();
        StatusText = deniedCount == 0 ? status : status + string.Format(CultureInfo.CurrentCulture, ResultsText.SkippedFormat, deniedCount);
    }

    private string FormatStatus()
    {
        if (Growth is { } growth)
        {
            return string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthStatusFormat, Root.FullPath, SizeFormatter.Format(ScannedBytes), Root.FileCount, growth.PreviousScannedAt.ToLocalTime());
        }

        return savedAt is { } saved
            ? string.Format(CultureInfo.CurrentCulture, ResultsText.SavedStatusFormat, Root.FullPath, SizeFormatter.Format(ScannedBytes), Root.FileCount, saved.ToLocalTime())
            : string.Format(CultureInfo.CurrentCulture, ResultsText.StatusFormat, Root.FullPath, SizeFormatter.Format(ScannedBytes), Root.FileCount, scanDuration.TotalSeconds);
    }
}
