using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace cDiskChart.Tests;

/// <summary>Creates file states .NET refuses to produce, such as raw timestamps, junctions and hard links.</summary>
internal static class ScanTestNativeMethods
{
    private const uint SetSparseControlCode = 0x000900C4;
    private const uint SetReparsePointControlCode = 0x000900A4;
    private const uint MountPointReparseTag = 0xA0000003;
    private const uint GenericWrite = 0x40000000;
    private const uint OpenExisting = 3;
    private const uint FlagBackupSemantics = 0x02000000;
    private const uint FlagOpenReparsePoint = 0x00200000;
    private const int HighPartShift = 32;
    private const int ReparseHeaderSize = 8;
    private const int DataLengthField = 4;
    private const int SubstituteLengthField = 10;
    private const int PrintOffsetField = 12;
    private const int PrintLengthField = 14;
    private const int MountPointHeaderSize = 8;
    private const int ThreadModeBackgroundBegin = 0x00010000;
    private const int ThreadModeBackgroundEnd = 0x00020000;
    private const int ErrorThreadModeAlreadyBackground = 400;
    private const int CharSize = sizeof(char);
    private const string NtPathPrefix = @"\??\";

    /// <summary>Sets the mount-point reparse data directly, so no shell process is needed to make a junction.</summary>
    public static bool TryCreateJunction(string linkPath, string targetPath)
    {
        Directory.CreateDirectory(linkPath);
        using var handle = CreateFile(linkPath, GenericWrite, 0, IntPtr.Zero, OpenExisting, FlagBackupSemantics | FlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return false;
        }

        var buffer = BuildMountPointBuffer(Path.GetFullPath(targetPath));
        return DeviceIoControl(handle, SetReparsePointControlCode, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero);
    }

    /// <summary>Writes a raw FILETIME as the last-write time, including values beyond DateTime's range.</summary>
    public static void SetRawLastWriteTime(string path, long fileTime)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Write);
        if (!SetFileTime(handle, IntPtr.Zero, IntPtr.Zero, ref fileTime))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Returns false when the file system or policy refuses hard links.</summary>
    public static bool TryCreateHardLink(string linkPath, string existingPath)
    {
        return CreateHardLink(linkPath, existingPath, IntPtr.Zero);
    }

    /// <summary>Returns false when the file system has no sparse support, so callers can skip.</summary>
    public static bool TryCreateSparseFile(string path, long logicalLength)
    {
        using (var handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite))
        {
            if (!DeviceIoControl(handle, SetSparseControlCode, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
            {
                return false;
            }

            RandomAccess.SetLength(handle, logicalLength);
        }

        return File.GetAttributes(path).HasFlag(FileAttributes.SparseFile);
    }

    /// <summary>Probes by asking to enter background mode, which fails only when the thread is already in it.</summary>
    public static bool IsThreadInBackgroundMode()
    {
        if (!SetThreadPriority(GetCurrentThread(), ThreadModeBackgroundBegin))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != ErrorThreadModeAlreadyBackground)
            {
                throw new Win32Exception(error);
            }

            return true;
        }

        // The probe itself entered background mode, so it leaves again to keep the thread as it was.
        if (!SetThreadPriority(GetCurrentThread(), ThreadModeBackgroundEnd))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return false;
    }

    public static long GetAllocatedSize(string path)
    {
        var low = GetCompressedFileSize(path, out var high);
        return ((long)high << HighPartShift) | low;
    }

    // REPARSE_DATA_BUFFER for a mount point: NT substitute name, then display name, each null-terminated.
    private static byte[] BuildMountPointBuffer(string targetPath)
    {
        var substitute = Encoding.Unicode.GetBytes(NtPathPrefix + targetPath);
        var print = Encoding.Unicode.GetBytes(targetPath);
        var dataLength = MountPointHeaderSize + substitute.Length + CharSize + print.Length + CharSize;
        var buffer = new byte[ReparseHeaderSize + dataLength];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, MountPointReparseTag);
        BinaryPrimitives.WriteUInt16LittleEndian(span[DataLengthField..], (ushort)dataLength);
        BinaryPrimitives.WriteUInt16LittleEndian(span[SubstituteLengthField..], (ushort)substitute.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(span[PrintOffsetField..], (ushort)(substitute.Length + CharSize));
        BinaryPrimitives.WriteUInt16LittleEndian(span[PrintLengthField..], (ushort)print.Length);
        substitute.CopyTo(span[(ReparseHeaderSize + MountPointHeaderSize)..]);
        print.CopyTo(span[(ReparseHeaderSize + MountPointHeaderSize + substitute.Length + CharSize)..]);
        return buffer;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] inBuffer, uint inBufferSize, IntPtr outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, IntPtr inBuffer, uint inBufferSize, IntPtr outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetCompressedFileSizeW")]
    private static extern uint GetCompressedFileSize(string fileName, out uint fileSizeHigh);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileTime(SafeFileHandle file, IntPtr creationTime, IntPtr lastAccessTime, ref long lastWriteTime);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateHardLinkW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadPriority(IntPtr thread, int priority);
}
