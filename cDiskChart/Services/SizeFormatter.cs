using System.Globalization;

namespace cDiskChart.Services;

/// <summary>Binary steps match Explorer; three significant digits keep list columns compact.</summary>
public static class SizeFormatter
{
    private const double UnitStep = 1024.0;
    private const double TwoDecimalsBelow = 10.0;
    private const double OneDecimalBelow = 100.0;
    private const int TwoDecimals = 2;
    private const int OneDecimal = 1;
    private const int NoDecimals = 0;

    private static readonly string[] units = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };
    private static readonly string[] formatsByDecimals = { "0", "0.0", "0.00" };

    public static string Format(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (bytes < UnitStep)
        {
            return $"{bytes.ToString(CultureInfo.CurrentCulture)} {units[0]}";
        }

        double value = bytes;
        var unitIndex = 0;
        while (value >= UnitStep && unitIndex < units.Length - 1)
        {
            value /= UnitStep;
            unitIndex++;
        }

        // Rounding before choosing unit and precision keeps 1023.99 KB from printing as "1024 KB".
        value = Math.Round(value, GetDecimals(value), MidpointRounding.AwayFromZero);
        if (value >= UnitStep && unitIndex < units.Length - 1)
        {
            value /= UnitStep;
            unitIndex++;
        }

        var format = formatsByDecimals[GetDecimals(value)];
        return $"{value.ToString(format, CultureInfo.CurrentCulture)} {units[unitIndex]}";
    }

    private static int GetDecimals(double value)
    {
        if (value < TwoDecimalsBelow)
        {
            return TwoDecimals;
        }

        return value < OneDecimalBelow ? OneDecimal : NoDecimals;
    }
}
