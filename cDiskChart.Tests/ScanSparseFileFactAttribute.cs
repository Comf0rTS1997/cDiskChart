namespace cDiskChart.Tests;

/// <summary>Skips with a reason when the temp volume cannot hold sparse files.</summary>
public sealed class ScanSparseFileFactAttribute : FactAttribute
{
    private const string ProbeFileName = "probe-sparse.bin";
    private const long ProbeLength = 1024 * 1024;

    private static readonly Lazy<bool> sparseFilesSupported = new(ProbeSparseFiles);

    public ScanSparseFileFactAttribute()
    {
        if (!sparseFilesSupported.Value)
        {
            Skip = "Skipped: the temp volume does not support sparse files.";
        }
    }

    private static bool ProbeSparseFiles()
    {
        using var directory = new ScanTestDirectory();
        return ScanTestNativeMethods.TryCreateSparseFile(directory.GetPath(ProbeFileName), ProbeLength);
    }
}
