namespace cDiskChart.Tests;

/// <summary>Fact that is skipped with a clear reason when directory junctions cannot be created.</summary>
public sealed class ScanJunctionFactAttribute : FactAttribute
{
    public ScanJunctionFactAttribute()
    {
        if (!ScanLinkSupport.JunctionsSupported)
        {
            Skip = "Skipped: this machine does not allow creating directory junctions.";
        }
    }
}
