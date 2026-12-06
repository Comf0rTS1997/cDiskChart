using cDiskChart.Mvvm;

namespace cDiskChart.ViewModels;

/// <summary>Shared by drive and folder rows so the home list handles both with one set of commands.</summary>
public abstract class StartLocationViewModel : MvvmObservableObject
{
    private readonly StartScanInfo? scan;
    private string scannedText = string.Empty;
    private ScanningViewModel? shownScan;
    private bool isScanning;

    protected StartLocationViewModel(string root, string name, string detailText, StartScanInfo? scan, DateTimeOffset now)
    {
        Root = root;
        Name = name;
        DetailText = detailText;
        this.scan = scan;
        IsScanned = scan is not null;
        RefreshAge(now);
    }

    public string Root { get; }

    public string Name { get; }

    public string DetailText { get; }

    public bool IsScanned { get; }

    public string ScannedText
    {
        get => scannedText;
        private set => SetProperty(ref scannedText, value, nameof(ScannedText));
    }

    /// <summary>The latest scan of this location, kept after it ends until the next rebuild so fading controls keep their data.</summary>
    public ScanningViewModel? Scan
    {
        get => shownScan;
        private set => SetProperty(ref shownScan, value, nameof(Scan));
    }

    /// <summary>True only while Scan runs, so the row shows its scanning controls.</summary>
    public bool IsScanning
    {
        get => isScanning;
        private set => SetProperty(ref isScanning, value, nameof(IsScanning));
    }

    /// <summary>Sets Scan before IsScanning, so the controls that appear already have their data.</summary>
    internal void AttachScan(ScanningViewModel running)
    {
        Scan = running;
        IsScanning = true;
    }

    internal void DetachScan()
    {
        IsScanning = false;
    }

    /// <summary>Re-words "Scanned 5 min ago" for the given time, so the note ages while home stays open.</summary>
    public void RefreshAge(DateTimeOffset now)
    {
        ScannedText = scan is null ? string.Empty : StartFormat.FormatScanned(now - scan.ScannedAt, scan.ScannedBytes);
    }
}
