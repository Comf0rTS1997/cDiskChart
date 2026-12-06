using System.IO;
using System.IO.Enumeration;

namespace cDiskChart.Scanning;

/// <summary>Length is what the scan charges; tag and ID stay 0 when the query cannot supply them.</summary>
internal readonly record struct ScanEntry(string Name, bool IsDirectory, long Length, DateTime LastModified, FileAttributes Attributes, uint ReparseTag, UInt128 FileId)
{
    // Win32 FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, which FileAttributes does not name.
    public const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    public const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    public const uint UnknownReparseTag = 0;
    public const uint SymbolicLinkTag = 0xA000000C;
    public const uint MountPointTag = 0xA0000003;
    public const uint WofTag = 0x80000017;

    // IsReparseTagNameSurrogate: the tag names another file system object, so following it would loop or double count.
    private const uint NameSurrogateBit = 0x20000000;

    private const FileAttributes CloudOnlyAttributes = RecallOnOpen | RecallOnDataAccess | FileAttributes.Offline;

    private static readonly long maxFileTime = DateTime.MaxValue.ToFileTimeUtc();

    public bool IsReparsePoint => (Attributes & FileAttributes.ReparsePoint) != 0;

    /// <summary>Cloud-only data occupies no local space, so such files count 0 bytes.</summary>
    public bool IsCloudOnly => !IsDirectory && (Attributes & CloudOnlyAttributes) != 0;

    /// <summary>Cloud, WOF and dedup tags hold real data and stay counted; only name surrogates are links.</summary>
    public bool HasLinkTag => (ReparseTag & NameSurrogateBit) != 0;

    public static ScanEntry FromSystemEntry(ref FileSystemEntry entry)
    {
        return new ScanEntry(entry.FileName.ToString(), entry.IsDirectory, entry.Length, ReadLastModified(ref entry), entry.Attributes, UnknownReparseTag, UInt128.Zero);
    }

    /// <summary>A corrupt timestamp maps to DateTime.MinValue so one bad file cannot abort the scan.</summary>
    public static DateTime FromFileTime(long fileTime)
    {
        if (fileTime < 0 || fileTime > maxFileTime)
        {
            return DateTime.MinValue;
        }

        return DateTime.FromFileTime(fileTime);
    }

    private static DateTime ReadLastModified(ref FileSystemEntry entry)
    {
        try
        {
            return entry.LastWriteTimeUtc.LocalDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            // A corrupt or hostile timestamp beyond year 9999 must not abort the scan.
            return DateTime.MinValue;
        }
    }
}
