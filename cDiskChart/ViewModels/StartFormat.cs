using System.Globalization;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Kept apart from the row view models so the home screen wording is unit-testable.</summary>
public static class StartFormat
{
    public const string JustNowText = "just now";

    private const string MinutesAgoFormat = "{0} min ago";
    private const string HoursAgoFormat = "{0} h ago";
    private const string DaysAgoFormat = "{0} d ago";
    private const string ScannedFormat = "Scanned {0} · {1}";
    private const string ScannedWithoutSizeFormat = "Scanned {0}";

    public static string FormatAge(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return JustNowText;
        }

        if (age < TimeSpan.FromHours(1))
        {
            return string.Format(CultureInfo.CurrentCulture, MinutesAgoFormat, (int)age.TotalMinutes);
        }

        return age < TimeSpan.FromDays(1)
            ? string.Format(CultureInfo.CurrentCulture, HoursAgoFormat, (int)age.TotalHours)
            : string.Format(CultureInfo.CurrentCulture, DaysAgoFormat, (int)age.TotalDays);
    }

    public static string FormatScanned(TimeSpan age, long? scannedBytes)
    {
        if (scannedBytes is not { } bytes)
        {
            return string.Format(CultureInfo.CurrentCulture, ScannedWithoutSizeFormat, FormatAge(age));
        }

        return string.Format(CultureInfo.CurrentCulture, ScannedFormat, FormatAge(age), SizeFormatter.Format(bytes));
    }
}
