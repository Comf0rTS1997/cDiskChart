namespace cDiskChart.Tests;

/// <summary>Created once per test class because writing thousands of files dominates the run time.</summary>
public sealed class ScanManyFilesFixture : IDisposable
{
    public const int FileCount = 3000;

    // Long names make each record large, so the directory spans several 64 KB query buffers.
    private const string NamePrefix = "a-deliberately-long-file-name-to-fill-buffers-";
    private const string NameFormat = "D5";
    private const string Extension = ".bin";

    private readonly ScanTestDirectory directory = new();

    public ScanManyFilesFixture()
    {
        for (var i = 0; i < FileCount; i++)
        {
            directory.CreateFile(NamePrefix + i.ToString(NameFormat) + Extension, 1);
        }
    }

    public string RootPath => directory.RootPath;

    public void Dispose()
    {
        directory.Dispose();
    }
}
