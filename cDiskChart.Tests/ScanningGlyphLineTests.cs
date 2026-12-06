using System.Windows.Markup;
using System.Windows.Media;
using cDiskChart.Controls;

namespace cDiskChart.Tests;

public sealed class ScanningGlyphLineTests
{
    private const double FontSize = 14.0;
    private const int Precision = 6;
    private const double NarrowWidth = 50.0;
    private const float PixelsPerDip = 1.0f;
    private const string FileCount = "4,562,029";
    private const string LongPath = @"C:\Windows\WinSxS\amd64_microsoft-windows-servicingstack_31bf3856ad364e35";
    private const char Ellipsis = '\u2026';

    private static readonly GlyphTypeface typeface = LoadTypeface();

    [Fact]
    public void Create_MapsEachCharacterToOneGlyph()
    {
        var line = ScanningGlyphLine.Create(FileCount, typeface, FontSize, double.PositiveInfinity, true)!;

        var expected = FileCount.Select(character => typeface.CharacterToGlyphMap[character]).ToList();
        Assert.Equal(expected, line.Glyphs);
        Assert.Equal(expected.Sum(glyph => typeface.AdvanceWidths[glyph] * FontSize), line.Width, Precision);
    }

    [Theory]
    [InlineData("\u6587\u4EF6")]
    [InlineData("e\u0301")]
    [InlineData("\u05D0\u05D1")]
    [InlineData("\uD83D\uDE00")]
    public void Create_TextThatNeedsShaping_ReturnsNull(string text)
    {
        Assert.Null(ScanningGlyphLine.Create(text, typeface, FontSize, double.PositiveInfinity, true));
    }

    [Fact]
    public void Create_TooWide_EndsInAnEllipsisThatFits()
    {
        var line = ScanningGlyphLine.Create(LongPath, typeface, FontSize, NarrowWidth, true)!;

        Assert.InRange(line.Width, 0, NarrowWidth);
        Assert.Equal(typeface.CharacterToGlyphMap[Ellipsis], line.Glyphs[^1]);
    }

    [Fact]
    public void Create_TooWideWithoutTrimming_KeepsEveryGlyph()
    {
        var line = ScanningGlyphLine.Create(LongPath, typeface, FontSize, NarrowWidth, false)!;

        Assert.Equal(LongPath.Length, line.Glyphs.Count);
        Assert.True(line.Width > NarrowWidth);
    }

    [Fact]
    public void CreateRun_EmptyText_HasNoRun()
    {
        var line = ScanningGlyphLine.Create(string.Empty, typeface, FontSize, NarrowWidth, true)!;

        Assert.Equal(0, line.Width);
        Assert.Null(line.CreateRun(FontSize, PixelsPerDip, XmlLanguage.Empty));
    }

    private static GlyphTypeface LoadTypeface()
    {
        Assert.True(new Typeface("Segoe UI").TryGetGlyphTypeface(out var loaded));
        return loaded;
    }
}
