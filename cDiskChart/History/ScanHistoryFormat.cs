using System.IO;
using System.Runtime.InteropServices;

namespace cDiskChart.History;

/// <summary>Header: magic, version, root path, scan time, scanned bytes (version 2 on); then a ZLib body of pre-order records in name order.</summary>
internal static class ScanHistoryFormat
{
    public const int Version = 2;

    // Version 1 lacks only the scanned bytes, so its snapshots still list, load and serve as a baseline.
    public const int OldestReadableVersion = 1;
    public const int ScannedBytesVersion = 2;

    public const byte FileKind = 1;
    public const byte DirectoryKind = 2;

    // The longest path Windows accepts, so any valid root path or name fits.
    public const int MaxTextLength = short.MaxValue;

    public const int FileBufferSize = 1024 * 1024;
    public const int BodyBufferSize = 64 * 1024;

    public static ReadOnlySpan<byte> Magic => "CDSH"u8;

    /// <summary>Raw UTF-16 keeps unpaired surrogates intact, which NTFS allows in names but UTF-8 would mangle.</summary>
    public static void WriteText(BinaryWriter writer, ReadOnlySpan<char> text)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, MaxTextLength);
        writer.Write7BitEncodedInt(text.Length);
        writer.Write(MemoryMarshal.AsBytes(text));
    }

    public static int ReadText(BinaryReader reader, char[] buffer)
    {
        var length = reader.Read7BitEncodedInt();
        if ((uint)length > (uint)buffer.Length)
        {
            throw new InvalidDataException($"Snapshot text length {length} is out of range.");
        }

        reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(buffer.AsSpan(0, length)));
        return length;
    }

    public static DateTimeOffset ToScannedAt(long utcTicks)
    {
        if (utcTicks < DateTimeOffset.MinValue.UtcTicks || utcTicks > DateTimeOffset.MaxValue.UtcTicks)
        {
            throw new InvalidDataException($"Snapshot scan time {utcTicks} is out of range.");
        }

        return new DateTimeOffset(utcTicks, TimeSpan.Zero);
    }

    /// <summary>These are what a truncated, corrupt or foreign snapshot throws, so it is treated as no baseline.</summary>
    public static bool IsDamagedSnapshot(Exception exception)
    {
        return exception is InvalidDataException or EndOfStreamException or FormatException;
    }
}
