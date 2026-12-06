namespace cDiskChart.Tests;

/// <summary>Skips with a reason when the file system drops Offline, our stand-in for cloud-only files.</summary>
public sealed class ScanOfflineFileFactAttribute : FactAttribute
{
    private const string ProbeFileName = "probe-offline.bin";

    private static readonly Lazy<bool> offlineAttributeSupported = new(ProbeOfflineAttribute);

    public ScanOfflineFileFactAttribute()
    {
        if (!offlineAttributeSupported.Value)
        {
            Skip = "Skipped: this file system does not keep the Offline attribute, so cloud-only files cannot be simulated.";
        }
    }

    /// <summary>Marks a file Offline and reports whether the attribute stuck.</summary>
    internal static bool TryMarkOffline(string path)
    {
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Offline);
        return File.GetAttributes(path).HasFlag(FileAttributes.Offline);
    }

    private static bool ProbeOfflineAttribute()
    {
        using var directory = new ScanTestDirectory();
        return TryMarkOffline(directory.CreateFile(ProbeFileName, 1));
    }
}
