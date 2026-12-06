using System.Windows;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Carries the position so the host can place a context menu at the click.</summary>
public sealed class SunburstNodeEventArgs : EventArgs
{
    public SunburstNodeEventArgs(FileNode node, Point position)
    {
        Node = node;
        Position = position;
    }

    public FileNode Node { get; }

    public Point Position { get; }
}
