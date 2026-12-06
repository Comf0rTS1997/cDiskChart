using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace cDiskChart.Scanning;

/// <summary>Asks the storage stack whether the scan root's volume pays a seek penalty, so worker counts suit the drive.</summary>
internal static class ScanDriveKindDetector
{
    private const string UncPrefix = @"\\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";
    private const string ExtendedPathPrefix = @"\\?\";
    private const string DevicePathPrefix = @"\\.\";
    private const int SeparatorAndTerminatorLength = 2;
    private const int VolumeGuidPathCapacity = 50;
    private const uint NoFlags = 0;
    private const char Terminator = '\0';

    /// <summary>Unknown whenever the volume cannot answer; may block on slow media, so never call it on the UI thread.</summary>
    public static ScanDriveKind Detect(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        if (IsNetworkPath(fullPath) || !TryGetVolumeDevicePath(fullPath, out var devicePath))
        {
            return ScanDriveKind.Unknown;
        }

        // Zero access queries device properties without admin rights and without touching the media.
        using var volume = ScanNativeMethods.CreateFile(
            devicePath,
            ScanNativeMethods.QueryDeviceAttributesAccess,
            ScanNativeMethods.FileShareRead | ScanNativeMethods.FileShareWrite,
            IntPtr.Zero,
            ScanNativeMethods.OpenExisting,
            NoFlags,
            IntPtr.Zero);
        return volume.IsInvalid ? ScanDriveKind.Unknown : QuerySeekPenalty(volume);
    }

    // Shares hide their disks, and asking would only send the query across the network to fail.
    private static bool IsNetworkPath(string fullPath)
    {
        if (fullPath.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return fullPath.StartsWith(UncPrefix, StringComparison.Ordinal)
            && !fullPath.StartsWith(ExtendedPathPrefix, StringComparison.Ordinal)
            && !fullPath.StartsWith(DevicePathPrefix, StringComparison.Ordinal);
    }

    // The volume GUID path also covers volumes mounted in a folder, which have no drive letter to open.
    private static bool TryGetVolumeDevicePath(string fullPath, out string devicePath)
    {
        devicePath = string.Empty;
        var volumePath = new char[fullPath.Length + SeparatorAndTerminatorLength];
        if (!ScanNativeMethods.GetVolumePathName(fullPath, volumePath, (uint)volumePath.Length))
        {
            return false;
        }

        var mountPoint = ReadTerminated(volumePath);
        if (ScanNativeMethods.GetDriveType(mountPoint) == ScanNativeMethods.DriveRemote)
        {
            return false;
        }

        var volumeName = new char[VolumeGuidPathCapacity];
        if (!ScanNativeMethods.GetVolumeNameForVolumeMountPoint(mountPoint, volumeName, (uint)volumeName.Length))
        {
            return false;
        }

        // With its trailing separator the path would open the volume's root directory instead of the device.
        devicePath = ReadTerminated(volumeName).TrimEnd(Path.DirectorySeparatorChar);
        return true;
    }

    private static ScanDriveKind QuerySeekPenalty(SafeFileHandle volume)
    {
        var query = new ScanNativeMethods.StoragePropertyQuery(ScanNativeMethods.StorageDeviceSeekPenaltyProperty, ScanNativeMethods.PropertyStandardQuery);
        var descriptorSize = (uint)Marshal.SizeOf<ScanNativeMethods.DeviceSeekPenaltyDescriptor>();
        var answered = ScanNativeMethods.DeviceIoControl(
            volume,
            ScanNativeMethods.IoctlStorageQueryProperty,
            query,
            (uint)Marshal.SizeOf<ScanNativeMethods.StoragePropertyQuery>(),
            out var descriptor,
            descriptorSize,
            out var bytesReturned,
            IntPtr.Zero);

        // RAID, VHD and some USB bridges refuse the property; the scan then runs with the Unknown policy.
        if (!answered || bytesReturned < descriptorSize)
        {
            return ScanDriveKind.Unknown;
        }

        return descriptor.IncursSeekPenalty != 0 ? ScanDriveKind.SeekPenalty : ScanDriveKind.NoSeekPenalty;
    }

    private static string ReadTerminated(char[] buffer)
    {
        var length = Array.IndexOf(buffer, Terminator);
        return new string(buffer, 0, length < 0 ? buffer.Length : length);
    }
}
