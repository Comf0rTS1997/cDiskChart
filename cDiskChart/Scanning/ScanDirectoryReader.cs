using System.Buffers.Binary;
using System.ComponentModel;
using System.IO;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace cDiskChart.Scanning;

/// <summary>One query per buffer yields size, allocation, reparse tag and file ID, avoiding a per-file open.</summary>
internal sealed class ScanDirectoryReader : IScanDirectorySource
{
    public const int BufferSize = 64 * 1024;

    private const int NoError = 0;
    private const int RetainedEntryCapacity = 64 * 1024;
    private const uint InvalidFileSize = 0xFFFFFFFF;
    private const int HighPartShift = 32;
    private const string ExtendedPathPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";
    private const string DevicePathPrefix = @"\\.\";
    private const string UncPrefix = @"\\";
    private const string CurrentDirectoryName = ".";
    private const string ParentDirectoryName = "..";
    private const FileAttributes AllocationSizedAttributes = FileAttributes.SparseFile | FileAttributes.Compressed;

    // FILE_ID_EXTD_DIR_INFO field offsets.
    private const int NextEntryOffsetField = 0;
    private const int LastWriteTimeField = 24;
    private const int EndOfFileField = 40;
    private const int AllocationSizeField = 48;
    private const int FileAttributesField = 56;
    private const int FileNameLengthField = 60;
    private const int ReparsePointTagField = 68;
    private const int FileIdLowField = 72;
    private const int FileIdHighField = 80;
    private const int FileNameField = 88;

    private static readonly EnumerationOptions fallbackOptions = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    private readonly byte[] buffer = new byte[BufferSize];
    private readonly ScanDirectoryQuery query;
    private readonly List<ScanEntry> entries = new();
    private bool extendedQueryUnsupported;

    public ScanDirectoryReader(ScanReadMode mode)
        : this(mode, QueryNative)
    {
    }

    public ScanDirectoryReader(ScanReadMode mode, ScanDirectoryQuery query)
    {
        this.query = query;
        extendedQueryUnsupported = mode == ScanReadMode.Fallback;
    }

    private enum QueryResult
    {
        Filled,
        End,
        Unsupported,
    }

    public IReadOnlyList<ScanEntry> Entries => entries;

    public void Read(string directoryPath, CancellationToken token)
    {
        if (entries.Count > RetainedEntryCapacity)
        {
            entries.Clear();
            entries.TrimExcess();
        }

        entries.Clear();
        if (extendedQueryUnsupported || !TryReadExtended(directoryPath, token))
        {
            ReadFallback(directoryPath, token);
        }
    }

    public static int QueryNative(SafeFileHandle directory, byte[] buffer)
    {
        var filled = ScanNativeMethods.GetFileInformationByHandleEx(directory, ScanNativeMethods.FileIdExtdDirectoryInfo, buffer, (uint)buffer.Length);
        return filled ? NoError : Marshal.GetLastPInvokeError();
    }

    /// <summary>False when the volume cannot be queried, so callers skip features that depend on its flags.</summary>
    public static bool TryGetVolumeFlags(string directoryPath, out uint flags)
    {
        using var handle = OpenDirectoryHandle(directoryPath);
        flags = 0;
        return !handle.IsInvalid && ScanNativeMethods.GetVolumeInformationByHandle(handle, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, out flags, IntPtr.Zero, 0);
    }

    private bool TryReadExtended(string directoryPath, CancellationToken token)
    {
        using var handle = OpenDirectoryHandle(directoryPath);
        if (handle.IsInvalid)
        {
            throw CreateException(Marshal.GetLastPInvokeError(), directoryPath);
        }

        var result = Query(handle, directoryPath, true);
        if (result == QueryResult.Unsupported)
        {
            extendedQueryUnsupported = true;
            return false;
        }

        while (result == QueryResult.Filled)
        {
            token.ThrowIfCancellationRequested();
            AddBufferedEntries(directoryPath);
            result = Query(handle, directoryPath, false);
        }

        return true;
    }

    private QueryResult Query(SafeFileHandle handle, string directoryPath, bool isFirstQuery)
    {
        var error = query(handle, buffer);
        if (error == NoError)
        {
            return QueryResult.Filled;
        }

        if (error is ScanNativeMethods.ErrorNoMoreFiles or ScanNativeMethods.ErrorFileNotFound)
        {
            return QueryResult.End;
        }

        // File systems without this information class reject it on the first call; plain enumeration takes over.
        if (isFirstQuery && error is ScanNativeMethods.ErrorInvalidParameter or ScanNativeMethods.ErrorInvalidLevel or ScanNativeMethods.ErrorNotSupported or ScanNativeMethods.ErrorInvalidFunction)
        {
            return QueryResult.Unsupported;
        }

        throw CreateException(error, directoryPath);
    }

    private void AddBufferedEntries(string directoryPath)
    {
        var offset = 0;
        while (true)
        {
            var record = buffer.AsSpan(offset);
            var nameLength = BinaryPrimitives.ReadInt32LittleEndian(record[FileNameLengthField..]);
            var name = MemoryMarshal.Cast<byte, char>(record.Slice(FileNameField, nameLength));
            if (name is not (CurrentDirectoryName or ParentDirectoryName))
            {
                entries.Add(ParseRecord(record, name.ToString(), directoryPath));
            }

            var next = BinaryPrimitives.ReadInt32LittleEndian(record[NextEntryOffsetField..]);
            if (next == 0)
            {
                return;
            }

            offset += next;
        }
    }

    private static ScanEntry ParseRecord(ReadOnlySpan<byte> record, string name, string directoryPath)
    {
        var attributes = (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(record[FileAttributesField..]);
        var isDirectory = (attributes & FileAttributes.Directory) != 0;
        var reparseTag = BinaryPrimitives.ReadUInt32LittleEndian(record[ReparsePointTagField..]);
        var endOfFile = BinaryPrimitives.ReadInt64LittleEndian(record[EndOfFileField..]);
        var allocation = BinaryPrimitives.ReadInt64LittleEndian(record[AllocationSizeField..]);
        var fileId = new UInt128(
            BinaryPrimitives.ReadUInt64LittleEndian(record[FileIdHighField..]),
            BinaryPrimitives.ReadUInt64LittleEndian(record[FileIdLowField..]));
        var entry = new ScanEntry(
            name,
            isDirectory,
            endOfFile,
            ScanEntry.FromFileTime(BinaryPrimitives.ReadInt64LittleEndian(record[LastWriteTimeField..])),
            attributes,
            reparseTag,
            fileId);
        if (isDirectory || entry.IsCloudOnly)
        {
            return entry;
        }

        // WOF data lives in an alternate stream, so only the file system can report its compressed size.
        if (entry.IsReparsePoint && reparseTag == ScanEntry.WofTag)
        {
            return entry with { Length = QueryCompressedSize(Path.Join(directoryPath, name), endOfFile) };
        }

        return (attributes & AllocationSizedAttributes) != 0 ? entry with { Length = Math.Min(endOfFile, allocation) } : entry;
    }

    private void ReadFallback(string directoryPath, CancellationToken token)
    {
        foreach (var entry in new FileSystemEnumerable<ScanEntry>(directoryPath, ScanEntry.FromSystemEntry, fallbackOptions))
        {
            token.ThrowIfCancellationRequested();
            entries.Add(NeedsCompressedSize(entry) ? entry with { Length = QueryCompressedSize(Path.Join(directoryPath, entry.Name), entry.Length) } : entry);
        }
    }

    // Plain enumeration exposes no allocation size or reparse tag, so possibly-WOF files ask the file system too.
    private static bool NeedsCompressedSize(ScanEntry entry)
    {
        return !entry.IsDirectory && !entry.IsCloudOnly && (entry.IsReparsePoint || (entry.Attributes & AllocationSizedAttributes) != 0);
    }

    // An unreadable file keeps its logical length rather than vanishing from the totals.
    private static long QueryCompressedSize(string filePath, long logicalLength)
    {
        var low = ScanNativeMethods.GetCompressedFileSize(ToExtendedPath(filePath), out var high);
        if (low == InvalidFileSize && Marshal.GetLastPInvokeError() != NoError)
        {
            return logicalLength;
        }

        return Math.Min(logicalLength, ((long)high << HighPartShift) | low);
    }

    private static SafeFileHandle OpenDirectoryHandle(string directoryPath)
    {
        return ScanNativeMethods.CreateFile(
            ToExtendedPath(directoryPath),
            ScanNativeMethods.FileListDirectory,
            ScanNativeMethods.FileShareRead | ScanNativeMethods.FileShareWrite | ScanNativeMethods.FileShareDelete,
            IntPtr.Zero,
            ScanNativeMethods.OpenExisting,
            ScanNativeMethods.FileFlagBackupSemantics,
            IntPtr.Zero);
    }

    // The extended prefix lifts the MAX_PATH limit for CreateFileW.
    private static string ToExtendedPath(string path)
    {
        if (path.StartsWith(ExtendedPathPrefix, StringComparison.Ordinal) || path.StartsWith(DevicePathPrefix, StringComparison.Ordinal))
        {
            return path;
        }

        return path.StartsWith(UncPrefix, StringComparison.Ordinal)
            ? ExtendedUncPrefix + path[UncPrefix.Length..]
            : ExtendedPathPrefix + path;
    }

    private static Exception CreateException(int error, string directoryPath)
    {
        var message = $"{new Win32Exception(error).Message} ({directoryPath})";
        return error == ScanNativeMethods.ErrorAccessDenied ? new UnauthorizedAccessException(message) : new IOException(message);
    }
}
