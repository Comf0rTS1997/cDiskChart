using System.IO;

namespace cDiskChart.Services;

public sealed class DriveService : IDriveService
{
    private const string FixedDriveLabel = "Local Disk";
    private const string RemovableDriveLabel = "Removable Disk";

    private readonly Func<IEnumerable<IDriveVolume>> enumerateVolumes;

    public DriveService()
        : this(DriveVolume.EnumerateSystemVolumes)
    {
    }

    internal DriveService(Func<IEnumerable<IDriveVolume>> enumerateVolumes)
    {
        this.enumerateVolumes = enumerateVolumes;
    }

    public IReadOnlyList<DriveEntry> GetDrives()
    {
        var drives = new List<DriveEntry>();
        foreach (var drive in enumerateVolumes())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)
            {
                continue;
            }

            var entry = TryCreateEntry(drive);
            if (entry != null)
            {
                drives.Add(entry);
            }
        }

        return drives;
    }

    private static DriveEntry? TryCreateEntry(IDriveVolume drive)
    {
        try
        {
            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? GetDefaultLabel(drive.DriveType) : drive.VolumeLabel;
            // TotalSize is quota-limited, so free space must come from the same per-user basis.
            return new DriveEntry(drive.Name, label, drive.TotalSize, drive.AvailableFreeSpace, drive.DriveType.ToString());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A drive can be ejected or locked between the IsReady check and the size query.
            return null;
        }
    }

    private static string GetDefaultLabel(DriveType driveType)
    {
        return driveType == DriveType.Removable ? RemovableDriveLabel : FixedDriveLabel;
    }
}
