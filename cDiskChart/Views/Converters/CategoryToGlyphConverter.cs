using System.Globalization;
using System.Windows;
using System.Windows.Data;
using cDiskChart.Models;

namespace cDiskChart.Views.Converters;

/// <summary>Reads glyphs from Themes/Glyphs.xaml so the code points are defined in one place.</summary>
[ValueConversion(typeof(FileCategory), typeof(string))]
public sealed class CategoryToGlyphConverter : IValueConverter
{
    private const string FallbackGlyphKey = "GlyphFile";

    private static readonly IReadOnlyDictionary<FileCategory, string> glyphKeys = new Dictionary<FileCategory, string>
    {
        [FileCategory.Folder] = "GlyphFolder",
        [FileCategory.Documents] = "GlyphDocument",
        [FileCategory.Images] = "GlyphImage",
        [FileCategory.Video] = "GlyphVideo",
        [FileCategory.Audio] = "GlyphAudio",
        [FileCategory.Archives] = "GlyphArchive",
        [FileCategory.Code] = "GlyphCode",
        [FileCategory.Applications] = "GlyphApplication",
        [FileCategory.System] = "GlyphSystem",
        [FileCategory.Other] = FallbackGlyphKey,
        [FileCategory.FreeSpace] = "GlyphFreeSpace",
        [FileCategory.Hidden] = "GlyphHidden",
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not FileCategory category)
        {
            return DependencyProperty.UnsetValue;
        }

        var key = glyphKeys.GetValueOrDefault(category, FallbackGlyphKey);
        return Application.Current.TryFindResource(key) ?? DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
