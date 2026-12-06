using System.Globalization;
using System.IO;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

public sealed class StartDriveViewModel : StartLocationViewModel
{
    // Drives this full are where cleanup matters, so the row turns to the caution colour.
    public const double NearlyFullFraction = 0.8;

    private const string RemovableDriveType = "Removable";
    private const string NameFormat = "{0} ({1})";
    private const string DetailFormat = "{0} {1}";
    private const string FreeFormat = "{0} free";
    private const string RemovableKindText = "Removable disk";
    private const string FixedKindText = "Local disk";

    public StartDriveViewModel(DriveEntry drive, StartScanInfo? scan, DateTimeOffset now)
        : base(drive.Root, FormatName(drive), FormatDetail(drive), scan, now)
    {
        var used = Math.Max(0, drive.Total - drive.Free);
        IsRemovable = drive.DriveType == RemovableDriveType;
        UsedFraction = drive.Total == 0 ? 0.0 : (double)used / drive.Total;
        IsNearlyFull = UsedFraction >= NearlyFullFraction;
        FreeText = string.Format(CultureInfo.CurrentCulture, FreeFormat, SizeFormatter.Format(drive.Free));
    }

    public bool IsRemovable { get; }

    public double UsedFraction { get; }

    public bool IsNearlyFull { get; }

    public string FreeText { get; }

    private static string FormatName(DriveEntry drive)
    {
        return string.Format(CultureInfo.CurrentCulture, NameFormat, drive.Label, drive.Root.TrimEnd(Path.DirectorySeparatorChar));
    }

    private static string FormatDetail(DriveEntry drive)
    {
        var kind = drive.DriveType == RemovableDriveType ? RemovableKindText : FixedKindText;
        return string.Format(CultureInfo.CurrentCulture, DetailFormat, SizeFormatter.Format(drive.Total), kind);
    }
}
