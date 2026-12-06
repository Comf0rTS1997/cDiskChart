namespace cDiskChart.Tests;

/// <summary>Test data lives under the repo's .testdata folder so tests never write outside the repository.</summary>
internal sealed class ScanTestDirectory : IDisposable
{
    private const string SolutionFileName = "cDiskChart.sln";
    private const string TestDataFolderName = ".testdata";
    private const string FolderNameFormat = "N";

    private static readonly EnumerationOptions linkAwareOptions = new() { AttributesToSkip = 0 };
    private static readonly Lazy<string> testDataRoot = new(FindTestDataRoot);

    public ScanTestDirectory()
    {
        RootPath = Path.Combine(testDataRoot.Value, Guid.NewGuid().ToString(FolderNameFormat));
        Directory.CreateDirectory(RootPath);
    }

    public string RootPath { get; }

    public string GetPath(string relativePath)
    {
        return Path.Combine(RootPath, relativePath);
    }

    public string CreateDirectory(string relativePath)
    {
        return Directory.CreateDirectory(GetPath(relativePath)).FullName;
    }

    public string CreateFile(string relativePath, int length)
    {
        var path = GetPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    public void Dispose()
    {
        RemoveLinks(new DirectoryInfo(RootPath));
        Directory.Delete(RootPath, true);
    }

    // Walking up from the test binaries finds the repo whether tests run from the repo or from a copy of it.
    private static string FindTestDataRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                return Path.Combine(directory.FullName, TestDataFolderName);
            }
        }

        throw new InvalidOperationException($"No {SolutionFileName} above {AppContext.BaseDirectory}; tests must run inside the repository.");
    }

    // Recursive delete unmounts junctions via DeleteVolumeMountPoint, which needs elevation, so links go first.
    private static void RemoveLinks(DirectoryInfo directory)
    {
        foreach (var subdirectory in directory.EnumerateDirectories("*", linkAwareOptions))
        {
            if (subdirectory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                subdirectory.Delete();
                continue;
            }

            RemoveLinks(subdirectory);
        }
    }
}
