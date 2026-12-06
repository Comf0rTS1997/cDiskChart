using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class CollectorViewModelTests
{
    private const int SmallLength = 1000;
    private const int LargeLength = 5000;

    [Fact]
    public async Task Add_FolderDropsItsCollectedDescendantsAndRejectsNewOnes()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var collector = new CollectorViewModel(CreateDeleter(root));
        var folder = ViewModelTestTree.Find(root, "Folder");
        var inner = ViewModelTestTree.Find(root, Path.Combine("Folder", "inner.txt"));

        collector.Add(inner);
        collector.Add(folder);

        Assert.Equal(new[] { folder }, collector.Nodes);
        Assert.Equal(folder.Size, collector.TotalSize);
        Assert.False(collector.CanAdd(inner));
        Assert.False(collector.CanAdd(root));
    }

    [Fact]
    public async Task Deleted_RemovesItemsInsideDeletedFoldersAndKeepsOthers()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var deleter = CreateDeleter(root);
        var collector = new CollectorViewModel(deleter);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var inner = ViewModelTestTree.Find(root, Path.Combine("Folder", "inner.txt"));
        var other = ViewModelTestTree.Find(root, "other.bin");
        collector.Add(inner);
        collector.Add(other);

        await deleter.DeleteAsync(new[] { folder });

        Assert.Equal(new[] { other }, collector.Nodes);
        Assert.Equal(other.Size, collector.TotalSize);
    }

    [Fact]
    public async Task DeleteAll_AsksInTheAppThenDeletesEverythingCollected()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var host = new ViewModelTestDialogHost();
        var deleter = ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs(), host);
        var collector = new CollectorViewModel(deleter);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var other = ViewModelTestTree.Find(root, "other.bin");
        collector.Add(folder);
        collector.Add(other);

        collector.DeleteAllCommand.Execute(null);
        await ((MvvmAsyncCommand)collector.DeleteAllCommand).LastRun;

        Assert.IsType<DeleteDialogViewModel>(Assert.Single(host.Shown));
        Assert.False(Directory.Exists(folder.FullPath));
        Assert.False(File.Exists(other.FullPath));
        Assert.Empty(root.Children);
        Assert.False(collector.HasItems);
    }

    private static NodeDeleter CreateDeleter(FileNode root)
    {
        return ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
    }

    private static ScanTestDirectory CreateDirectory()
    {
        var directory = new ScanTestDirectory();
        directory.CreateFile(Path.Combine("Folder", "inner.txt"), SmallLength);
        directory.CreateFile(Path.Combine("Folder", "second.txt"), SmallLength);
        directory.CreateFile("other.bin", LargeLength);
        return directory;
    }
}
