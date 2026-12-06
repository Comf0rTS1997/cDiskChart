using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsItemViewModelTests
{
    private const string RootPath = @"C:\root";
    private const string FolderName = "logs";
    private const string UsageFileCountFormat = "{0:N0} file(s)";
    private const long FileSize = 100;
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Fact]
    public void Detail_ForUnknownModifiedDate_IsBlank()
    {
        var (root, actions) = CreateRoot();
        var file = FileNode.CreateFile("undated.bin", FileSize, DateTime.MinValue);
        root.AddChild(file);

        var row = new ResultsItemViewModel(file, root, actions, false);

        Assert.Equal(string.Empty, row.DetailText);
    }

    [Fact]
    public void Detail_ForHardLinkDuplicate_SaysTheSizeIsCountedElsewhere()
    {
        var (root, actions) = CreateRoot();
        var link = FileNode.CreateFile("copy.dll", FileSize, modified);
        link.SetHardLinkRole(false, FileSize);
        root.AddChild(link);

        var row = new ResultsItemViewModel(link, root, actions, false);

        Assert.True(row.IsHardLinkDuplicate);
        Assert.Contains("counted elsewhere", row.DetailText);
    }

    [Fact]
    public void Detail_ForCloudOnlyFile_SaysItIsNotStoredLocally()
    {
        var (root, actions) = CreateRoot();
        var cloud = FileNode.CreateCloudOnlyFile("photo.jpg", modified);
        root.AddChild(cloud);

        var row = new ResultsItemViewModel(cloud, root, actions, false);

        Assert.True(row.IsCloudOnly);
        Assert.Contains("not stored on this disk", row.DetailText);
    }

    [Fact]
    public void GrowthRow_ReadsAsAnAdditionAndCountsNewOrGrownFiles()
    {
        var (root, actions) = CreateRoot();
        var folder = FileNode.CreateDirectory(FolderName, modified);
        root.AddChild(folder);
        folder.AddChild(FileNode.CreateFile("grown.log", FileSize, modified));

        var row = new ResultsItemViewModel(folder, root, actions, false, true);

        Assert.Equal(string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthSizeFormat, SizeFormatter.Format(FileSize)), row.SizeText);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, ResultsText.GrowthFileCountFormat, 1), row.DetailText);
    }

    [Fact]
    public void UsageRow_KeepsPlainSizeAndFileCount()
    {
        var (root, actions) = CreateRoot();
        var folder = FileNode.CreateDirectory(FolderName, modified);
        root.AddChild(folder);
        folder.AddChild(FileNode.CreateFile("kept.log", FileSize, modified));

        var row = new ResultsItemViewModel(folder, root, actions, false);

        Assert.Equal(SizeFormatter.Format(FileSize), row.SizeText);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, UsageFileCountFormat, 1), row.DetailText);
    }

    private static (FileNode Root, NodeActionsViewModel Actions) CreateRoot()
    {
        var root = FileNode.CreateRoot(RootPath, modified);
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        var dialogs = new ViewModelTestDialogs();
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs);
        var collector = new CollectorViewModel(deleter);
        var actions = new NodeActionsViewModel(fileActions, dialogs, collector, deleter, ViewModelTestTree.NoScanCommand());
        return (root, actions);
    }
}
