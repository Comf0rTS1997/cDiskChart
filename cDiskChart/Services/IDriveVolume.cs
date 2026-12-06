using System.IO;

namespace cDiskChart.Services;

/// <summary>Seam over the sealed DriveInfo so drive filtering can be tested without real drives.</summary>
internal interface IDriveVolume
{
    string Name { get; }

    DriveType DriveType { get; }

    bool IsReady { get; }

    /// <summary>Throws like DriveInfo when the drive goes away, so callers keep their error handling.</summary>
    string VolumeLabel { get; }

    long TotalSize { get; }

    long AvailableFreeSpace { get; }
}
