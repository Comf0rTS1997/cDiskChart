namespace cDiskChart.Tests;

/// <summary>Creates directory links for scanner tests and probes once whether this machine allows them.</summary>
internal static class ScanLinkSupport
{
    private const string ProbeLinkName = "probe-link";
    private const string ProbeTargetName = "probe-target";

    private static readonly Lazy<bool> junctionsSupported = new(() => Probe(TryCreateJunction));
    private static readonly Lazy<bool> symbolicLinksSupported = new(() => Probe(TryCreateDirectorySymbolicLink));

    public static bool JunctionsSupported => junctionsSupported.Value;

    public static bool SymbolicLinksSupported => symbolicLinksSupported.Value;

    public static bool TryCreateJunction(string linkPath, string targetPath)
    {
        return ScanTestNativeMethods.TryCreateJunction(linkPath, targetPath);
    }

    public static bool TryCreateDirectorySymbolicLink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Symbolic links need Developer Mode or elevation; a refusal means unsupported here.
            return false;
        }
    }

    private static bool Probe(Func<string, string, bool> createLink)
    {
        using var directory = new ScanTestDirectory();
        var target = directory.CreateDirectory(ProbeTargetName);
        return createLink(directory.GetPath(ProbeLinkName), target);
    }
}
