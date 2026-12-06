using System.Globalization;
using System.IO;
using System.Text;
using cDiskChart.Models;

namespace cDiskChart.Services;

public sealed class CsvExportService : ICsvExportService
{
    private const string Header = "path,name,type,size,files,percent of root,modified";
    private const string RecordSeparator = "\r\n";
    private const char FieldSeparator = ',';
    private const char Quote = '"';
    private const string EscapedQuote = "\"\"";
    private const string PercentFormat = "0.00";
    private const string ModifiedFormat = "yyyy-MM-dd HH:mm:ss";
    private const double PercentScale = 100.0;
    private const string FormulaGuard = "'";

    private static readonly char[] charactersRequiringQuotes = { FieldSeparator, Quote, '\r', '\n' };

    // Spreadsheets run cells starting with these as formulas (CSV injection).
    private static readonly char[] formulaTriggers = { '=', '+', '-', '@' };

    public void Export(FileNode root, string filePath)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        using var writer = CreateWriter(filePath);
        writer.WriteLine(Header);
        var scopeBytes = GetScannedBytes(root);

        // Paths are built incrementally because FileNode.FullPath walks all ancestors per call.
        var pending = new Stack<(FileNode Node, string Path)>();
        pending.Push((root, root.FullPath));
        while (pending.Count > 0)
        {
            var (node, path) = pending.Pop();
            WriteRecord(writer, node, path, scopeBytes);
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                var child = node.Children[i];
                pending.Push((child, child.IsSynthetic ? child.FullPath : Path.Join(path, child.Name)));
            }
        }
    }

    public void Export(FileNode scope, IEnumerable<FileNode> nodes, string filePath)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        var scopeBytes = GetScannedBytes(scope);
        using var writer = CreateWriter(filePath);
        writer.WriteLine(Header);
        foreach (var node in nodes)
        {
            WriteRecord(writer, node, node.FullPath, scopeBytes);
        }
    }

    internal static string EscapeField(string value)
    {
        var guarded = value.Length > 0 && formulaTriggers.Contains(value[0]) ? FormulaGuard + value : value;
        if (guarded.IndexOfAny(charactersRequiringQuotes) < 0)
        {
            return guarded;
        }

        return Quote + guarded.Replace(Quote.ToString(), EscapedQuote) + Quote;
    }

    private static StreamWriter CreateWriter(string filePath)
    {
        return new StreamWriter(filePath, false, new UTF8Encoding(true)) { NewLine = RecordSeparator };
    }

    private static long GetScannedBytes(FileNode node)
    {
        var scanned = node.Size;
        var children = node.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i].IsSynthetic)
            {
                scanned -= children[i].Size;
            }
        }

        return scanned;
    }

    // Percent is of the export scope's scanned bytes (free and hidden space excluded), so synthetic rows have none.
    private static void WriteRecord(TextWriter writer, FileNode node, string path, long scopeBytes)
    {
        var percent = node.IsSynthetic || scopeBytes == 0
            ? string.Empty
            : (GetScannedBytes(node) * PercentScale / scopeBytes).ToString(PercentFormat, CultureInfo.InvariantCulture);
        // MinValue marks an unknown date, such as in a reopened saved scan, and 0001-01-01 would misstate it.
        var modified = node.IsSynthetic || node.LastModified == DateTime.MinValue
            ? string.Empty
            : node.LastModified.ToString(ModifiedFormat, CultureInfo.InvariantCulture);
        writer.Write(EscapeField(path));
        writer.Write(FieldSeparator);
        writer.Write(EscapeField(node.Name));
        writer.Write(FieldSeparator);
        writer.Write(EscapeField(FileCategoryInfo.GetDisplayName(node.Category)));
        writer.Write(FieldSeparator);
        writer.Write(node.Size.ToString(CultureInfo.InvariantCulture));
        writer.Write(FieldSeparator);
        writer.Write(node.FileCount.ToString(CultureInfo.InvariantCulture));
        writer.Write(FieldSeparator);
        writer.Write(percent);
        writer.Write(FieldSeparator);
        writer.WriteLine(modified);
    }
}
