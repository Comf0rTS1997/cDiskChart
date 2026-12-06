using System.IO;
using System.IO.Compression;
using System.Text;

namespace cDiskChart.History;

/// <summary>Writes one snapshot; disposing finishes the compressed body and closes the file.</summary>
internal sealed class ScanHistoryWriter : IDisposable
{
    private readonly BinaryWriter body;

    public ScanHistoryWriter(string path, string rootPath, DateTimeOffset scannedAt, long scannedBytes)
    {
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, ScanHistoryFormat.FileBufferSize);
        WriteHeader(file, rootPath, scannedAt, scannedBytes);

        // The buffer turns many tiny record writes into few large compressor calls.
        var compressed = new ZLibStream(file, CompressionLevel.Fastest);
        body = new BinaryWriter(new BufferedStream(compressed, ScanHistoryFormat.BodyBufferSize));
    }

    public void WriteDirectory(string name, int childCount)
    {
        body.Write(ScanHistoryFormat.DirectoryKind);
        ScanHistoryFormat.WriteText(body, name);
        body.Write7BitEncodedInt(childCount);
    }

    public void WriteFile(string name, long size)
    {
        body.Write(ScanHistoryFormat.FileKind);
        ScanHistoryFormat.WriteText(body, name);
        body.Write7BitEncodedInt64(size);
    }

    public void Dispose()
    {
        body.Dispose();
    }

    private static void WriteHeader(FileStream file, string rootPath, DateTimeOffset scannedAt, long scannedBytes)
    {
        using var header = new BinaryWriter(file, Encoding.UTF8, true);
        header.Write(ScanHistoryFormat.Magic);
        header.Write(ScanHistoryFormat.Version);
        ScanHistoryFormat.WriteText(header, rootPath);
        header.Write(scannedAt.UtcTicks);
        header.Write(scannedBytes);
    }
}
