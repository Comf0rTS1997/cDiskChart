using System.Globalization;
using System.Windows;
using System.Windows.Data;
using cDiskChart.Models;

namespace cDiskChart.Views.Converters;

/// <summary>Maps a FileCategory to the shared palette brush so list, legend and chart colors always agree.</summary>
[ValueConversion(typeof(FileCategory), typeof(System.Windows.Media.Brush))]
public sealed class CategoryToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is FileCategory category ? FileCategoryInfo.GetBrush(category) : DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
