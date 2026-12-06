using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class NodeDeleterTests
{
    private const int FirstLength = 1000;
    private const int SecondLength = 3000;
    private const int FolderFileCount = 5;
    private const int PollIntervalMilliseconds = 10;
    private const int GateObservationMilliseconds = 150;
    private const string PermanentWording = "permanently";
    private const string UndoWording = "cannot be undone";
    private static readonly TimeSpan pollTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task DeleteAsync_AsksInTheAppWithPermanentWording_AndDecliningDeletesNothing()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var first = ViewModelTestTree.Find(root, "first.txt");
        var dialogs = new ViewModelTestDialogs();
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        var host = new ViewModelTestDialogHost { ConfirmsDeletes = false };
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs, host);

        await deleter.DeleteAsync(new[] { first });

        var asked = Assert.IsType<DeleteDialogViewModel>(Assert.Single(host.Shown));
        Assert.Contains(first.Name, asked.Message);
        Assert.Contains(PermanentWording, asked.Message);
        Assert.Contains(UndoWording, asked.Warning);
        Assert.Equal(0, dialogs.ConfirmCalls);
        Assert.Equal(0, fileActions.DeleteCalls);
        Assert.True(File.Exists(first.FullPath));
        Assert.Same(root, first.Parent);
        Assert.Null(host.Current);
        Assert.False(deleter.IsBusy);
    }

    [Fact]
    public async Task DeleteAsync_Confirmed_DeletesFromDiskAndDetachesTheTargets()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var first = ViewModelTestTree.Find(root, "first.txt");
        var second = ViewModelTestTree.Find(root, "second.txt");
        var host = new ViewModelTestDialogHost();
        var deleter = ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs(), host);
        IReadOnlyList<NodeRemoval>? reported = null;
        deleter.DetachCompleted += removed => reported = removed;

        await deleter.DeleteAsync(new[] { first });

        Assert.False(File.Exists(first.FullPath));
        Assert.Null(first.Parent);
        Assert.Same(root, second.Parent);
        Assert.Equal(SecondLength, root.Size);
        Assert.Equal(new[] { new NodeRemoval(first, root) }, reported);
        Assert.Null(host.Current);
        Assert.False(deleter.IsBusy);
    }

    [Fact]
    public async Task DeleteAsync_PartialDelete_DetachesOnlyTheGoneDescendantsAndFixesTotals()
    {
        using var directory = CreateFolderDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var locked = ViewModelTestTree.Find(root, Path.Combine("Folder", "file2.bin"));
        var sub = ViewModelTestTree.Find(root, Path.Combine("Folder", "Sub"));
        var dialogs = new ViewModelTestDialogs();
        var deleter = ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), dialogs);

        using (new FileStream(locked.FullPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await deleter.DeleteAsync(new[] { folder });
        }

        Assert.Same(root, folder.Parent);
        Assert.Same(folder, locked.Parent);
        Assert.Null(sub.Parent);
        Assert.Equal(new[] { locked }, folder.Children);
        Assert.Equal(locked.Size, folder.Size);
        Assert.Equal(1, folder.FileCount);
        Assert.Equal(locked.Size, root.Size);
        Assert.Equal(new[] { locked.Name }, Directory.EnumerateFileSystemEntries(folder.FullPath).Select(Path.GetFileName));
        var error = Assert.Single(dialogs.Errors);
        Assert.Contains(locked.FullPath, error);
    }

    [Fact]
    public async Task DeleteAsync_CancelMidRun_ClosesTheDialogAndKeepsTheTreeTruthful()
    {
        using var directory = CreateFolderDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var host = new ViewModelTestDialogHost();
        var dialogs = new ViewModelTestDialogs();
        var service = new FileActionService(TimeProvider.System);
        var fileActions = new ViewModelTestFileActions(
            (paths, progress, cancellationToken) => service.DeletePermanentlyAsync(paths, new CancelOnFirstReport(host), cancellationToken));
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs, host);
        var filesBefore = folder.FileCount;

        await deleter.DeleteAsync(new[] { folder });

        var onDisk = FilesOnDisk(folder.FullPath);
        Assert.Equal(filesBefore - 1, onDisk.Count);
        Assert.Equal(onDisk.Keys.Order(), FilesInTree(folder).Order());
        Assert.Equal(onDisk.Values.Sum(), folder.Size);
        Assert.Equal(onDisk.Count, folder.FileCount);
        Assert.Equal(folder.Size, root.Size);
        Assert.Null(host.Current);
        Assert.Empty(dialogs.Errors);
        Assert.False(deleter.IsBusy);
    }

    [Fact]
    public async Task DeleteAsync_WaitsForRunningTreeReadsBeforeDetaching()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var first = ViewModelTestTree.Find(root, "first.txt");
        var deleter = ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = deleter.ReadTreeAsync(() => HoldRead(readStarted, releaseRead));
        await readStarted.Task;

        var delete = deleter.DeleteAsync(new[] { first });
        await WaitUntilAsync(() => !File.Exists(first.FullPath));
        await Task.Delay(GateObservationMilliseconds);

        Assert.False(delete.IsCompleted);
        Assert.Same(root, first.Parent);

        releaseRead.SetResult();
        await read;
        await delete;
        Assert.Null(first.Parent);
    }

    [Fact]
    public async Task FindGoneThenDetachAll_KeepsNodesThatSurvived()
    {
        using var directory = CreateFolderDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var kept = ViewModelTestTree.Find(root, Path.Combine("Folder", "file0.bin"));
        var sub = ViewModelTestTree.Find(root, Path.Combine("Folder", "Sub"));
        var result = ViewModelTestDeletes.Partly(new[] { folder.FullPath, kept.FullPath, sub.FullPath }, new[] { folder.FullPath }, Array.Empty<DeleteFailure>(), true);
        var gone = folder.Children.Where(child => child != kept && child != sub).ToList();

        var removed = NodeDeleter.DetachAll(NodeDeleter.FindGone(new[] { folder }, result));

        Assert.Equal(gone.OrderBy(node => node.Name), removed.Select(removal => removal.Node).OrderBy(node => node.Name));
        Assert.All(removed, removal => Assert.Same(folder, removal.FormerParent));
        Assert.Equal(new[] { sub, kept }.OrderBy(node => node.Name), folder.Children.OrderBy(node => node.Name));
        Assert.Equal(kept.Size + sub.Size, root.Size);
    }

    [Fact]
    public async Task DeleteAsync_WithFailures_ShowsOneErrorAfterTheDialogCloses()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var first = ViewModelTestTree.Find(root, "first.txt");
        var second = ViewModelTestTree.Find(root, "second.txt");
        var host = new ViewModelTestDialogHost();
        var dialogs = new ViewModelTestDialogs();
        var failures = new[] { new DeleteFailure(first.FullPath, "denied"), new DeleteFailure(second.FullPath, "in use") };
        var fileActions = new ViewModelTestFileActions(
            (paths, progress, cancellationToken) => Task.FromResult(ViewModelTestDeletes.Partly(paths, Array.Empty<string>(), failures, false)));
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs, host);

        await deleter.DeleteAsync(new[] { first, second });

        var error = Assert.Single(dialogs.Errors);
        Assert.Contains(first.FullPath, error);
        Assert.Contains(second.FullPath, error);
        Assert.Same(root, first.Parent);
        Assert.Same(root, second.Parent);
        Assert.Null(host.Current);
    }

    [Fact]
    public async Task RowAction_And_SelectionShortcut_AskThroughTheDeleteDialog()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var first = ViewModelTestTree.Find(root, "first.txt");
        var second = ViewModelTestTree.Find(root, "second.txt");
        var host = new ViewModelTestDialogHost { ConfirmsDeletes = false };
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        var dialogs = new ViewModelTestDialogs();
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs, host);
        var results = ViewModelTestTree.CreateResults(root, deleter, fileActions, dialogs);

        results.Actions.DeleteCommand.Execute(first);
        await ((MvvmAsyncCommand)results.Actions.DeleteCommand).LastRun;
        results.SelectedNode = second;
        results.DeleteSelectedCommand.Execute(null);
        await ((MvvmAsyncCommand)results.Actions.DeleteCommand).LastRun;

        Assert.All(host.Shown, shown => Assert.IsType<DeleteDialogViewModel>(shown));
        Assert.Contains(first.Name, ((DeleteDialogViewModel)host.Shown[0]).Message);
        Assert.Contains(second.Name, ((DeleteDialogViewModel)host.Shown[1]).Message);
        Assert.Equal(0, fileActions.DeleteCalls);
    }

    [Fact]
    public async Task IsActionable_RejectsNodesUnderADetachedFolder()
    {
        using var directory = new ScanTestDirectory();
        directory.CreateFile(Path.Combine("Folder", "inner.txt"), FirstLength);
        var root = await ViewModelTestTree.ScanAsync(directory);
        var folder = ViewModelTestTree.Find(root, "Folder");
        var inner = ViewModelTestTree.Find(root, Path.Combine("Folder", "inner.txt"));
        var deleter = ViewModelTestTree.CreateDeleter(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        Assert.True(deleter.IsActionable(inner));

        folder.Detach();

        Assert.False(deleter.IsActionable(inner));
        Assert.False(deleter.IsActionable(root));
    }

    // Blocks a pool thread on purpose: the test needs a read that stays open until it says so.
    private static int HoldRead(TaskCompletionSource started, TaskCompletionSource release)
    {
        started.SetResult();
        release.Task.Wait();
        return 0;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + pollTimeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition was not reached in time.");
            await Task.Delay(PollIntervalMilliseconds);
        }
    }

    private static Dictionary<string, long> FilesOnDisk(string folderPath)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        return new DirectoryInfo(folderPath).EnumerateFiles("*", options).ToDictionary(file => Path.GetRelativePath(folderPath, file.FullName), file => file.Length);
    }

    private static List<string> FilesInTree(FileNode folder)
    {
        return ResultsTreeQueries.FindAll(folder, node => !node.IsDirectory).Select(node => Path.GetRelativePath(folder.FullPath, node.FullPath)).ToList();
    }

    private static ScanTestDirectory CreateDirectory()
    {
        var directory = new ScanTestDirectory();
        directory.CreateFile("first.txt", FirstLength);
        directory.CreateFile("second.txt", SecondLength);
        return directory;
    }

    // Folder holds file0..file4 and Sub with one file, each a different size so the totals are easy to tell apart.
    private static ScanTestDirectory CreateFolderDirectory()
    {
        var directory = new ScanTestDirectory();
        for (var index = 0; index < FolderFileCount; index++)
        {
            directory.CreateFile(Path.Combine("Folder", $"file{index}.bin"), FirstLength + index);
        }

        directory.CreateFile(Path.Combine("Folder", "Sub", "inner.bin"), SecondLength);
        return directory;
    }

    /// <summary>Presses Cancel as soon as the first file is gone, like a user hitting Esc mid-run.</summary>
    private sealed class CancelOnFirstReport : IProgress<DeleteProgress>
    {
        private readonly ViewModelTestDialogHost host;
        private int reports;

        public CancelOnFirstReport(ViewModelTestDialogHost host)
        {
            this.host = host;
        }

        public void Report(DeleteProgress value)
        {
            if (Interlocked.Increment(ref reports) == 1)
            {
                host.PressCancel();
            }
        }
    }
}
