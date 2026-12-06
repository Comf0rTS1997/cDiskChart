using System.IO;

namespace cDiskChart.ViewModels;

/// <summary>A folder gets a row only while it is scanned, because folder scans are neither kept nor saved.</summary>
public sealed class StartFolderViewModel : StartLocationViewModel
{
    public StartFolderViewModel(string root, DateTimeOffset now)
        : base(root, FormatName(root), root, null, now)
    {
    }

    private static string FormatName(string root)
    {
        var name = Path.GetFileName(root);
        return name.Length == 0 ? root : name;
    }
}
