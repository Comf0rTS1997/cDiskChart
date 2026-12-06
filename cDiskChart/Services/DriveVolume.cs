using System.IO;

namespace cDiskChart.Services;

/// <summary>Forwards to DriveInfo without caching, so a vanished drive still throws at the point of use.</summary>
internal sealed class DriveVolume : IDriveVolume
{
    private readonly DriveInfo drive;

    public DriveVolume(DriveInfo drive)
    {
        this.drive = drive;
    }

    public string Name => drive.Name;

    public DriveType DriveType => drive.DriveType;

    public bool IsReady => drive.IsReady;

    public string VolumeLabel => drive.VolumeLabel;

    public long TotalSize => drive.TotalSize;

    public long AvailableFreeSpace => drive.AvailableFreeSpace;

    public static IEnumerable<IDriveVolume> EnumerateSystemVolumes()
    {
        return DriveInfo.GetDrives().Select(drive => new DriveVolume(drive));
    }
}
