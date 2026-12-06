using System.Windows;
using cDiskChart.Models;

namespace cDiskChart.Views;

/// <summary>A private format keeps in-app drags from landing in Explorer as file moves.</summary>
public static class CollectorDragData
{
    private const string Format = "cDiskChart.FileNode";

    public static void Start(DependencyObject source, FileNode node)
    {
        var data = new DataObject(Format, node);
        DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
    }

    public static FileNode? Read(IDataObject data)
    {
        return data.GetDataPresent(Format) ? data.GetData(Format) as FileNode : null;
    }
}
