using cDiskChart.Models;

namespace cDiskChart.Controls;

internal static class SunburstTree
{
    public static bool IsWithin(FileNode node, FileNode ancestor)
    {
        for (FileNode? current = node; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    public static FileNode FindTop(FileNode node)
    {
        FileNode top = node;
        while (top.Parent is not null)
        {
            top = top.Parent;
        }

        return top;
    }
}
