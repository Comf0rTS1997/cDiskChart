using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using cDiskChart.Controls;
using cDiskChart.ViewModels;

namespace cDiskChart.Views;

/// <summary>Event plumbing the chart and list need; every decision is forwarded to the view model.</summary>
public partial class ResultsView : UserControl
{
    private const string NodeContextMenuKey = "NodeContextMenu";

    private ResultsViewModel? viewModel;
    private ResultsItemViewModel? dragCandidate;
    private Point dragStart;

    public ResultsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    // Each reveal gets its own layout and render pass, so no single frame pays for the whole screen.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        RevealInLaterFrame(ChartArea, () => RevealInLaterFrame(SidePanel, () => RevealInLaterFrame(CollectorShelf, null)));
    }

    private void RevealInLaterFrame(UIElement part, Action? next)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            part.Visibility = Visibility.Visible;
            next?.Invoke();
        });
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (viewModel is not null)
        {
            viewModel.SearchFocusRequested -= OnSearchFocusRequested;
        }

        viewModel = e.NewValue as ResultsViewModel;
        if (viewModel is not null)
        {
            viewModel.SearchFocusRequested += OnSearchFocusRequested;
        }
    }

    private void OnSearchFocusRequested(object? sender, EventArgs e)
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnRowMouseEnter(object sender, MouseEventArgs e)
    {
        ExecuteHover((sender as FrameworkElement)?.DataContext);
    }

    private void OnRowMouseLeave(object sender, MouseEventArgs e)
    {
        ExecuteHover(null);
    }

    private void ExecuteHover(object? row)
    {
        var command = viewModel?.HoverCommand;
        if (command is null || !command.CanExecute(row))
        {
            return;
        }

        command.Execute(row);
    }

    private void OnChartNodeContextRequested(object? sender, SunburstNodeEventArgs e)
    {
        if (viewModel is null)
        {
            return;
        }

        var menu = (ContextMenu)FindResource(NodeContextMenuKey);
        menu.DataContext = new NodeItemViewModel(e.Node, viewModel.Actions);
        menu.PlacementTarget = Chart;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private void OnChartNodeDragStarted(object? sender, SunburstNodeEventArgs e)
    {
        if (!AllowsCollectorDrag())
        {
            return;
        }

        CollectorDragData.Start(Chart, e.Node);
    }

    // Growth screens hide the shelf, so a drag there would only show a no-drop cursor.
    private bool AllowsCollectorDrag()
    {
        return viewModel is { Actions.AllowsRemoval: true };
    }

    // Selections made by the view model (search hit, folder just left) can sit outside the virtualized viewport.
    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ItemsList.SelectedItem is null)
        {
            return;
        }

        ItemsList.ScrollIntoView(ItemsList.SelectedItem);
    }

    private void OnListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        dragStart = e.GetPosition(ItemsList);
        var container = ItemsControl.ContainerFromElement(ItemsList, (DependencyObject)e.OriginalSource) as ListBoxItem;
        dragCandidate = container?.DataContext as ResultsItemViewModel;
    }

    private void OnListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (dragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var offset = e.GetPosition(ItemsList) - dragStart;
        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var node = dragCandidate.Node;
        dragCandidate = null;
        if (node.IsSynthetic || !AllowsCollectorDrag())
        {
            return;
        }

        CollectorDragData.Start(ItemsList, node);
    }
}
