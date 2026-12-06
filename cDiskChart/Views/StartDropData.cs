using System.IO;
using System.Windows;

namespace cDiskChart.Views;

/// <summary>Home scans one location at a time, so only a drop of exactly one existing folder counts.</summary>
public static class StartDropData
{
    public static string? ReadFolder(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return null;
        }

        if (data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } paths)
        {
            return null;
        }

        return Directory.Exists(paths[0]) ? paths[0] : null;
    }
}
