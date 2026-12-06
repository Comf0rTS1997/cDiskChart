using System.Globalization;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Kept apart from the view model so the user-facing wording is unit-testable.</summary>
public static class ScanningFormat
{
    public const string EstimatingText = "Estimating…";
    public const string FinishingUpText = "Finishing up…";
    public const string UnderAMinuteText = "Less than a minute left";

    private const string MinutesFormat = "About {0} min left";
    private const string HoursFormat = "About {0} h {1} min left";
    private const string RateFormat = "{0:N0} files/s · {1}/s";
    private const string SummaryFormat = "{0} · {1}";
    private const string ElapsedFormat = "{0}:{1:00}";
    private const string PercentFormat = "P0";
    private const string DriveBasisText = "Progress is measured against the space used on this drive.";
    private const string RescanBasisText = "Progress is measured against the previous scan of this location.";
    private const string FolderBasisText = "Rough estimate from the folders found so far.";
    private const double PercentScale = 100.0;
    private const int PercentNoiseDigits = 6;
    private const int MinutesPerHour = 60;

    public static string FormatEta(ScanningEstimate estimate)
    {
        if (!estimate.HasEstimate)
        {
            return EstimatingText;
        }

        if (estimate.IsFinishingUp)
        {
            return FinishingUpText;
        }

        if (estimate.Remaining is not { } remaining)
        {
            return EstimatingText;
        }

        return FormatRemaining(remaining);
    }

    /// <summary>Shared with the delete dialog, so both say how long is left in the same words.</summary>
    public static string FormatRemaining(TimeSpan remaining)
    {
        if (remaining < TimeSpan.FromMinutes(1))
        {
            return UnderAMinuteText;
        }

        var minutes = (int)Math.Round(remaining.TotalMinutes, MidpointRounding.AwayFromZero);
        return minutes < MinutesPerHour
            ? string.Format(CultureInfo.CurrentCulture, MinutesFormat, minutes)
            : string.Format(CultureInfo.CurrentCulture, HoursFormat, minutes / MinutesPerHour, minutes % MinutesPerHour);
    }

    /// <summary>Rounds down, so 99.6% never reads as 100%; float noise goes first, so 0.29 still reads 29%.</summary>
    public static string FormatPercent(double fraction)
    {
        var floored = Math.Floor(Math.Round(fraction * PercentScale, PercentNoiseDigits)) / PercentScale;
        return floored.ToString(PercentFormat, CultureInfo.CurrentCulture);
    }

    public static string FormatRate(double filesPerSecond, double bytesPerSecond)
    {
        var bytes = SizeFormatter.Format((long)Math.Max(0, bytesPerSecond));
        return string.Format(CultureInfo.CurrentCulture, RateFormat, Math.Max(0, filesPerSecond), bytes);
    }

    public static string FormatElapsed(TimeSpan elapsed)
    {
        return string.Format(CultureInfo.CurrentCulture, ElapsedFormat, (int)elapsed.TotalMinutes, elapsed.Seconds);
    }

    /// <summary>Joins two parts of the home row's one-line status, like "42 % · About 3 min left".</summary>
    public static string FormatSummary(string lead, string detail)
    {
        return string.Format(CultureInfo.CurrentCulture, SummaryFormat, lead, detail);
    }

    public static string DescribeBasis(ScanningEstimateBasis basis)
    {
        return basis.Kind switch
        {
            ScanningEstimateKind.DriveUsage => DriveBasisText,
            ScanningEstimateKind.PreviousScan => RescanBasisText,
            _ => FolderBasisText,
        };
    }
}
