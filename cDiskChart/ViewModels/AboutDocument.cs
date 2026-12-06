using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace cDiskChart.ViewModels;

/// <summary>A legal text as styled blocks, read from the small Markdown subset LICENSE and THIRD-PARTY-NOTICES.md use.</summary>
public sealed class AboutDocument
{
    private const char HeadingMarker = '#';
    private const char WordSeparator = ' ';
    private const int SubheadingLevel = 3;
    private const string ListItemMarker = "- ";
    private const char LineBreak = '\n';

    private AboutDocument(string title, IReadOnlyList<AboutDocumentBlock> blocks)
    {
        Title = title;
        Blocks = blocks;
    }

    public string Title { get; }

    public IReadOnlyList<AboutDocumentBlock> Blocks { get; }

    /// <summary>Blank lines end a block; the lines inside one are joined, since the files wrap them for plain-text readers.</summary>
    internal static AboutDocument Parse(string title, string text)
    {
        var blocks = new List<AboutDocumentBlock>();
        var pendingText = new StringBuilder();
        var pendingKind = AboutDocumentBlockKind.Paragraph;

        void Flush()
        {
            if (pendingText.Length > 0)
            {
                blocks.Add(new AboutDocumentBlock(pendingKind, pendingText.ToString()));
                pendingText.Clear();
            }

            pendingKind = AboutDocumentBlockKind.Paragraph;
        }

        foreach (var rawLine in text.ReplaceLineEndings(LineBreak.ToString()).Split(LineBreak))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            if (TryReadHeading(line, out var heading))
            {
                Flush();
                blocks.Add(heading);
                continue;
            }

            if (line.StartsWith(ListItemMarker, StringComparison.Ordinal))
            {
                Flush();
                pendingKind = AboutDocumentBlockKind.ListItem;
                line = line[ListItemMarker.Length..];
            }

            if (pendingText.Length > 0)
            {
                pendingText.Append(WordSeparator);
            }

            pendingText.Append(line);
        }

        Flush();
        return new AboutDocument(title, blocks);
    }

    private static bool TryReadHeading(string line, [NotNullWhen(true)] out AboutDocumentBlock? heading)
    {
        var level = 0;
        while (level < line.Length && line[level] == HeadingMarker)
        {
            level++;
        }

        // Markdown wants a space after the hashes, so "#1" stays ordinary text.
        if (level == 0 || level == line.Length || line[level] != WordSeparator)
        {
            heading = null;
            return false;
        }

        var kind = level >= SubheadingLevel ? AboutDocumentBlockKind.Subheading : AboutDocumentBlockKind.Heading;
        heading = new AboutDocumentBlock(kind, line[level..].Trim());
        return true;
    }
}
