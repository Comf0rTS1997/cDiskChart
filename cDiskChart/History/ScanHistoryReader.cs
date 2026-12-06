using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace cDiskChart.History;

/// <summary>Streams an old snapshot one record at a time, so memory never grows with its size.</summary>
internal sealed class ScanHistoryReader : IDisposable
{
    private const int EndOfStream = -1;

    private readonly Stream file;
    private readonly BinaryReader body;
    private readonly char[] name = new char[ScanHistoryFormat.MaxTextLength];
    private int nameLength;

    private ScanHistoryReader(Stream file)
    {
        this.file = file;
        var decompressed = new ZLibStream(file, CompressionMode.Decompress);
        body = new BinaryReader(new BufferedStream(decompressed, ScanHistoryFormat.BodyBufferSize));
    }

    public string RootPath { get; private set; } = string.Empty;

    public DateTimeOffset ScannedAt { get; private set; }

    /// <summary>Null for a version 1 snapshot, which did not record it.</summary>
    public long? ScannedBytes { get; private set; }

    /// <summary>The fields below describe the record read last.</summary>
    public bool IsDirectory { get; private set; }

    public ReadOnlySpan<char> Name => name.AsSpan(0, nameLength);

    public long Size { get; private set; }

    public int ChildCount { get; private set; }

    /// <summary>Null when there is no snapshot; a damaged header throws.</summary>
    public static ScanHistoryReader? Open(string path)
    {
        var file = OpenFile(path);
        return file == null ? null : OpenStream(file);
    }

    /// <summary>Null when there is no snapshot or it was saved for another root; a damaged header throws.</summary>
    public static ScanHistoryReader? Open(string path, string rootPath)
    {
        return RequireRoot(Open(path), rootPath);
    }

    /// <summary>Takes over the stream; null when it holds another root's snapshot, and a damaged header throws.</summary>
    public static ScanHistoryReader? Open(Stream snapshot, string rootPath)
    {
        return RequireRoot(OpenStream(snapshot), rootPath);
    }

    /// <summary>Null when there is no snapshot; the copy frees the file at once, since a save cannot replace a file that is still open.</summary>
    public static MemoryStream? Copy(string path)
    {
        using var file = OpenFile(path);
        if (file == null)
        {
            return null;
        }

        var copy = new MemoryStream((int)Math.Min(file.Length, Array.MaxLength));
        file.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }

    public void ReadRecord()
    {
        var kind = body.ReadByte();
        nameLength = ScanHistoryFormat.ReadText(body, name);
        IsDirectory = kind == ScanHistoryFormat.DirectoryKind;
        if (IsDirectory)
        {
            Size = 0;
            ChildCount = RequireNonNegative(body.Read7BitEncodedInt());
            return;
        }

        if (kind != ScanHistoryFormat.FileKind)
        {
            throw new InvalidDataException($"Snapshot record kind {kind} is unknown.");
        }

        Size = RequireNonNegative(body.Read7BitEncodedInt64());
        ChildCount = 0;
    }

    /// <summary>Skips the given number of records together with everything below them.</summary>
    public void Skip(long records, CancellationToken cancellationToken)
    {
        var left = records;
        while (left > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadRecord();
            left += ChildCount - 1;
        }
    }

    public void SkipChildren(CancellationToken cancellationToken)
    {
        Skip(ChildCount, cancellationToken);
    }

    /// <summary>Reading to the end makes ZLib verify its checksum, so silent corruption is caught too.</summary>
    public void VerifyEnd()
    {
        if (body.BaseStream.ReadByte() != EndOfStream)
        {
            throw new InvalidDataException("Snapshot has data after its last record.");
        }
    }

    public void Dispose()
    {
        body.Dispose();
    }

    private static FileStream? OpenFile(string path)
    {
        try
        {
            // Delete sharing lets a clear delete the snapshot while this one still reads it; a replacing save fails until it closes.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, ScanHistoryFormat.FileBufferSize, FileOptions.SequentialScan);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // A store that never saved has no folder yet, which is just another way of having no snapshot.
            return null;
        }
    }

    private static ScanHistoryReader OpenStream(Stream snapshot)
    {
        var reader = new ScanHistoryReader(snapshot);
        var opened = false;
        try
        {
            reader.ReadHeader();
            opened = true;
            return reader;
        }
        finally
        {
            if (!opened)
            {
                reader.Dispose();
            }
        }
    }

    private static ScanHistoryReader? RequireRoot(ScanHistoryReader? reader, string rootPath)
    {
        // A hash collision or a renamed root must not pass as this root's baseline.
        if (reader == null || reader.RootPath.Equals(rootPath, StringComparison.OrdinalIgnoreCase))
        {
            return reader;
        }

        reader.Dispose();
        return null;
    }

    private static T RequireNonNegative<T>(T value)
        where T : INumber<T>
    {
        if (T.IsNegative(value))
        {
            throw new InvalidDataException($"Snapshot value {value} is negative.");
        }

        return value;
    }

    private void ReadHeader()
    {
        using var header = new BinaryReader(file, Encoding.UTF8, true);
        Span<byte> magic = stackalloc byte[ScanHistoryFormat.Magic.Length];
        file.ReadExactly(magic);
        if (!magic.SequenceEqual(ScanHistoryFormat.Magic))
        {
            throw new InvalidDataException("File is not a scan history snapshot.");
        }

        var version = header.ReadInt32();
        if (version < ScanHistoryFormat.OldestReadableVersion || version > ScanHistoryFormat.Version)
        {
            throw new InvalidDataException($"Snapshot format version {version} is not supported.");
        }

        nameLength = ScanHistoryFormat.ReadText(header, name);
        RootPath = Name.ToString();
        ScannedAt = ScanHistoryFormat.ToScannedAt(header.ReadInt64());
        ScannedBytes = version >= ScanHistoryFormat.ScannedBytesVersion ? RequireNonNegative(header.ReadInt64()) : null;
    }
}
