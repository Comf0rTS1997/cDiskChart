namespace cDiskChart.Tests;

/// <summary>Skips with a reason, since symbolic links need Developer Mode or elevation.</summary>
public sealed class ScanSymbolicLinkFactAttribute : FactAttribute
{
    public ScanSymbolicLinkFactAttribute()
    {
        if (!ScanLinkSupport.SymbolicLinksSupported)
        {
            Skip = "Skipped: this machine does not allow creating directory symbolic links.";
        }
    }
}
