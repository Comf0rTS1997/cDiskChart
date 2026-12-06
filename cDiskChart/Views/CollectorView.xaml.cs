using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.ViewModels;

namespace cDiskChart.Views;

/// <summary>Drag and drop is view plumbing, so it lives here and only forwards to the add command.</summary>
public partial class CollectorView : UserControl
{
    private const string DropTargetBrushKey = "SubtleFillColorSecondaryBrush";
    private const string DropTargetBorderKey = "AccentFillColorDefaultBrush";

    public CollectorView()
    {
        InitializeComponent();
    }

    // The shelf only scrolls sideways, so the wheel scrolls it sideways instead of doing nothing.
    private void OnShelfMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var shelf = (ScrollViewer)sender;
        if (shelf.ScrollableWidth <= 0)
        {
            return;
        }

        shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        var accepted = UpdateEffects(e);
        SetDropHighlight(accepted);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        UpdateEffects(e);
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);
        var node = AcceptableNode(e);
        if (node is null)
        {
            return;
        }

        ((CollectorViewModel)DataContext).AddCommand.Execute(node);
        e.Handled = true;
    }

    private bool UpdateEffects(DragEventArgs e)
    {
        var accepted = AcceptableNode(e) is not null;
        e.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        return accepted;
    }

    private FileNode? AcceptableNode(DragEventArgs e)
    {
        var node = CollectorDragData.Read(e.Data);
        if (node is null || DataContext is not CollectorViewModel collector)
        {
            return null;
        }

        return collector.AddCommand.CanExecute(node) ? node : null;
    }

    private void SetDropHighlight(bool highlighted)
    {
        if (!highlighted)
        {
            DropZone.ClearValue(Border.BackgroundProperty);
            DropZone.ClearValue(Border.BorderBrushProperty);
            return;
        }

        DropZone.SetResourceReference(Border.BackgroundProperty, DropTargetBrushKey);
        DropZone.SetResourceReference(Border.BorderBrushProperty, DropTargetBorderKey);
    }
}
