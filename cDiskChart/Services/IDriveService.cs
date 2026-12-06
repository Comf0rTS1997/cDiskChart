namespace cDiskChart.Services;

public interface IDriveService
{
    /// <summary>Only ready fixed and removable drives, since the others cannot be scanned reliably.</summary>
    IReadOnlyList<DriveEntry> GetDrives();
}
