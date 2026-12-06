using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>Glyphs for text that needs no shaping; Create returns null otherwise, so the caller shapes that text instead.</summary>
internal sealed class ScanningGlyphLine
{
    private const char Ellipsis = '\u2026';
    private const int LeftToRightBidiLevel = 0;

    // One glyph per character with no contextual forms, marks or bidi, so cmap lookups draw what shaping would.
    private static readonly (char First, char Last)[] unshapedRanges =
    {
        ('\u0020', '\u007E'),
        ('\u00A0', '\u00AC'),
        ('\u00AE', '\u024F'),
        ('\u0370', '\u04FF'),
        ('\u2010', '\u2027'),
        ('\u2030', '\u205E'),
    };

    private readonly GlyphTypeface typeface;
    private readonly double fontSize;
    private readonly ushort[] glyphs;
    private readonly double[] advances;

    private ScanningGlyphLine(GlyphTypeface typeface, double fontSize, List<ushort> glyphs, List<double> advances, double width)
    {
        this.typeface = typeface;
        this.fontSize = fontSize;
        this.glyphs = glyphs.ToArray();
        this.advances = advances.ToArray();
        Width = width;
    }

    public IReadOnlyList<ushort> Glyphs => glyphs;

    public double Width { get; }

    /// <summary>A line wider than maxWidth ends in an ellipsis when trim is set, like TextTrimming.CharacterEllipsis.</summary>
    public static ScanningGlyphLine? Create(string text, GlyphTypeface typeface, double fontSize, double maxWidth, bool trim)
    {
        var glyphs = new List<ushort>(text.Length);
        var advances = new List<double>(text.Length);
        var width = 0.0;
        foreach (var character in text)
        {
            if (!TryMap(character, typeface, fontSize, out var glyph, out var advance))
            {
                return null;
            }

            glyphs.Add(glyph);
            advances.Add(advance);
            width += advance;
        }

        if (!trim || width <= maxWidth)
        {
            return new ScanningGlyphLine(typeface, fontSize, glyphs, advances, width);
        }

        return Trim(glyphs, advances, typeface, fontSize, maxWidth);
    }

    /// <summary>Null for empty text, because a GlyphRun needs at least one glyph.</summary>
    public GlyphRun? CreateRun(double baseline, float pixelsPerDip, XmlLanguage language)
    {
        if (glyphs.Length == 0)
        {
            return null;
        }

        return new GlyphRun(
            typeface,
            LeftToRightBidiLevel,
            isSideways: false,
            fontSize,
            pixelsPerDip,
            glyphs,
            new Point(0, baseline),
            advances,
            glyphOffsets: null,
            characters: null,
            deviceFontName: null,
            clusterMap: null,
            caretStops: null,
            language);
    }

    private static ScanningGlyphLine? Trim(List<ushort> glyphs, List<double> advances, GlyphTypeface typeface, double fontSize, double maxWidth)
    {
        if (!TryMap(Ellipsis, typeface, fontSize, out var ellipsis, out var ellipsisAdvance))
        {
            return null;
        }

        var kept = 0;
        var width = ellipsisAdvance;
        while (kept < glyphs.Count && width + advances[kept] <= maxWidth)
        {
            width += advances[kept];
            kept++;
        }

        glyphs.RemoveRange(kept, glyphs.Count - kept);
        advances.RemoveRange(kept, advances.Count - kept);
        glyphs.Add(ellipsis);
        advances.Add(ellipsisAdvance);
        return new ScanningGlyphLine(typeface, fontSize, glyphs, advances, width);
    }

    private static bool TryMap(char character, GlyphTypeface typeface, double fontSize, out ushort glyph, out double advance)
    {
        advance = 0;
        if (!IsUnshaped(character) || !typeface.CharacterToGlyphMap.TryGetValue(character, out glyph))
        {
            glyph = 0;
            return false;
        }

        advance = typeface.AdvanceWidths[glyph] * fontSize;
        return true;
    }

    private static bool IsUnshaped(char character)
    {
        foreach (var (first, last) in unshapedRanges)
        {
            if (character >= first && character <= last)
            {
                return true;
            }
        }

        return false;
    }
}
