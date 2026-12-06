using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace cDiskChart.Scanning;

internal static class ScanNativeMethods
{
    public const uint FileListDirectory = 0x0001;
    public const uint FileShareRead = 0x0001;
    public const uint FileShareWrite = 0x0002;
    public const uint FileShareDelete = 0x0004;
    public const uint OpenExisting = 3;
    public const uint FileFlagBackupSemantics = 0x02000000;
    public const int FileIdExtdDirectoryInfo = 0x13;
    public const uint FileSupportsHardLinks = 0x00400000;
    public const uint QueryDeviceAttributesAccess = 0;
    public const uint DriveRemote = 4;
    public const uint IoctlStorageQueryProperty = 0x002D1400;
    public const int StorageDeviceSeekPenaltyProperty = 7;
    public const int PropertyStandardQuery = 0;
    public const int ThreadModeBackgroundBegin = 0x00010000;
    public const int ThreadModeBackgroundEnd = 0x00020000;

    public const int ErrorFileNotFound = 2;
    public const int ErrorAccessDenied = 5;
    public const int ErrorInvalidFunction = 1;
    public const int ErrorNoMoreFiles = 18;
    public const int ErrorNotSupported = 50;
    public const int ErrorInvalidParameter = 87;
    public const int ErrorInvalidLevel = 124;
    public const int ErrorThreadModeAlreadyBackground = 400;
    public const int ErrorThreadModeNotBackground = 401;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    public static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass, byte[] buffer, uint bufferSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetCompressedFileSizeW")]
    public static extern uint GetCompressedFileSize(string fileName, out uint fileSizeHigh);

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetVolumeInformationByHandleW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumeInformationByHandle(SafeFileHandle file, IntPtr volumeName, uint volumeNameSize, IntPtr serialNumber, IntPtr maxComponentLength, out uint fileSystemFlags, IntPtr fileSystemName, uint fileSystemNameSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetVolumePathNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumePathName(string fileName, [Out] char[] volumePathName, uint bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetVolumeNameForVolumeMountPointW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumeNameForVolumeMountPoint(string volumeMountPoint, [Out] char[] volumeName, uint bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetDriveTypeW")]
    public static extern uint GetDriveType(string rootPathName);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, in StoragePropertyQuery inBuffer, uint inBufferSize, out DeviceSeekPenaltyDescriptor outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll")]
    public static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetThreadPriority(IntPtr thread, int priority);

    /// <summary>STORAGE_PROPERTY_QUERY; the trailing byte pads it to the size drivers validate.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct StoragePropertyQuery
    {
        public readonly int PropertyId;
        public readonly int QueryType;
        public readonly byte AdditionalParameters;

        public StoragePropertyQuery(int propertyId, int queryType)
        {
            PropertyId = propertyId;
            QueryType = queryType;
            AdditionalParameters = 0;
        }
    }

    /// <summary>DEVICE_SEEK_PENALTY_DESCRIPTOR; IncursSeekPenalty is a one-byte BOOLEAN.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct DeviceSeekPenaltyDescriptor
    {
        public readonly uint Version;
        public readonly uint Size;
        public readonly byte IncursSeekPenalty;
    }
}
