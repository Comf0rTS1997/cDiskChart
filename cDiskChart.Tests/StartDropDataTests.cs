using System.Windows;
using cDiskChart.Views;

namespace cDiskChart.Tests;

public sealed class StartDropDataTests
{
    private const string FileName = "notes.txt";
    private const int FileLength = 1;
    private const string FirstFolderName = "First";
    private const string SecondFolderName = "Second";

    [Fact]
    public void ReadFolder_OneExistingDirectory_ReturnsItsPath()
    {
        using var directory = new ScanTestDirectory();
        var data = new DataObject(DataFormats.FileDrop, new[] { directory.RootPath });

        Assert.Equal(directory.RootPath, StartDropData.ReadFolder(data));
    }

    [Fact]
    public void ReadFolder_AFile_ReturnsNull()
    {
        using var directory = new ScanTestDirectory();
        var file = directory.CreateFile(FileName, FileLength);
        var data = new DataObject(DataFormats.FileDrop, new[] { file });

        Assert.Null(StartDropData.ReadFolder(data));
    }

    [Fact]
    public void ReadFolder_TwoDirectories_ReturnsNull()
    {
        using var directory = new ScanTestDirectory();
        var folders = new[] { directory.CreateDirectory(FirstFolderName), directory.CreateDirectory(SecondFolderName) };
        var data = new DataObject(DataFormats.FileDrop, folders);

        Assert.Null(StartDropData.ReadFolder(data));
    }

    [Fact]
    public void ReadFolder_WithoutFileDrop_ReturnsNull()
    {
        using var directory = new ScanTestDirectory();
        var data = new DataObject(DataFormats.UnicodeText, directory.RootPath);

        Assert.Null(StartDropData.ReadFolder(data));
    }
}
