namespace cDiskChart.Tests;

/// <summary>Fact that is skipped with a clear reason when the temp volume refuses hard links.</summary>
public sealed class ScanHardLinkFactAttribute : FactAttribute
{
    private const string ProbeFileName = "probe-target.bin";
    private const string ProbeLinkName = "probe-link.bin";

    private static readonly Lazy<bool> hardLinksSupported = new(ProbeHardLinks);

    public ScanHardLinkFactAttribute()
    {
        if (!hardLinksSupported.Value)
        {
            Skip = "Skipped: the temp volume does not allow creating hard links.";
        }
    }

    private static bool ProbeHardLinks()
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateFile(ProbeFileName, 1);
        return ScanTestNativeMethods.TryCreateHardLink(directory.GetPath(ProbeLinkName), target);
    }
}
