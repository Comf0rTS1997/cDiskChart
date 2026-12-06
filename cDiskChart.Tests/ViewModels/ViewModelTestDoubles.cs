using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

/// <summary>Records errors so tests can assert what the user would have been told.</summary>
internal sealed class ViewModelTestDialogs : IDialogService
{
    public List<string> Errors { get; } = new();

    public bool ConfirmResult { get; set; } = true;

    public int ConfirmCalls { get; private set; }

    /// <summary>What the folder picker returns; null acts like a canceled picker.</summary>
    public string? PickedFolder { get; set; }

    public string? PickFolder(string title)
    {
        return PickedFolder;
    }

    public string? PickSaveFile(string title, string filter, string defaultFileName)
    {
        return null;
    }

    public bool Confirm(string title, string message)
    {
        ConfirmCalls++;
        return ConfirmResult;
    }

    public void ShowError(string title, string message)
    {
        Errors.Add(message);
    }

    public void ShowInfo(string title, string message)
    {
    }
}

/// <summary>The delete step comes from the test, so deletes stay inside a temp folder.</summary>
internal sealed class ViewModelTestFileActions : IFileActionService
{
    private readonly Func<IReadOnlyList<string>, IProgress<DeleteProgress>, CancellationToken, Task<DeleteResult>> delete;

    public ViewModelTestFileActions(Func<IReadOnlyList<string>, IProgress<DeleteProgress>, CancellationToken, Task<DeleteResult>> delete)
    {
        this.delete = delete;
    }

    public int DeleteCalls { get; private set; }

    /// <summary>The app's own permanent delete, so only use it on trees scanned from a test folder.</summary>
    public static ViewModelTestFileActions DeletingForReal()
    {
        return new ViewModelTestFileActions(new FileActionService(TimeProvider.System).DeletePermanentlyAsync);
    }

    /// <summary>Reports every target gone without touching the disk, for trees that only exist in memory.</summary>
    public static ViewModelTestFileActions PretendingToDelete()
    {
        return new ViewModelTestFileActions((paths, progress, cancellationToken) => Task.FromResult(ViewModelTestDeletes.AllGone()));
    }

    public Task<DeleteResult> DeletePermanentlyAsync(IReadOnlyList<string> paths, IProgress<DeleteProgress> progress, CancellationToken cancellationToken)
    {
        DeleteCalls++;
        return delete(paths, progress, cancellationToken);
    }

    public void RevealInExplorer(string path)
    {
    }

    public void Open(string path)
    {
    }

    public void ShowProperties(string path)
    {
    }

    public void CopyPath(string path)
    {
    }
}

/// <summary>Builds delete results by hand, so deleter tests can describe any outcome the disk could produce.</summary>
internal static class ViewModelTestDeletes
{
    public static DeleteResult AllGone()
    {
        return Partly(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<DeleteFailure>(), false);
    }

    public static DeleteResult Partly(IEnumerable<string> survivors, IEnumerable<string> partlyDeleted, IReadOnlyList<DeleteFailure> failures, bool isCanceled)
    {
        var survivorSet = new HashSet<string>(survivors, StringComparer.OrdinalIgnoreCase);
        var partlySet = new HashSet<string>(partlyDeleted, StringComparer.OrdinalIgnoreCase);
        return new DeleteResult(default, failures, survivorSet, partlySet, isCanceled);
    }
}

/// <summary>Answers each prompt at once like a user would, so deleter tests need no shell yet still see what was asked.</summary>
internal sealed class ViewModelTestDialogHost : IShellDialogHost
{
    public bool ConfirmsDeletes { get; set; } = true;

    public List<ShellDialogViewModel> Shown { get; } = new();

    public ShellDialogViewModel? Current { get; private set; }

    public bool TryShow(ShellDialogViewModel dialog)
    {
        if (Current is not null)
        {
            return false;
        }

        Current = dialog;
        Shown.Add(dialog);
        if (ConfirmsDeletes)
        {
            dialog.DestructiveCommand?.Execute(null);
            return true;
        }

        PressCancel();
        return true;
    }

    public void Close(ShellDialogViewModel dialog)
    {
        if (Current == dialog)
        {
            Current = null;
        }
    }

    /// <summary>What Esc or the footer's Cancel button does in the shell.</summary>
    public void PressCancel()
    {
        if (Current is not null && Current.RequestClose())
        {
            Current = null;
        }
    }
}

/// <summary>Builds a real folder tree on disk and scans it, so delete tests can check the disk afterwards.</summary>
internal static class ViewModelTestTree
{
    public static async Task<FileNode> ScanAsync(ScanTestDirectory directory)
    {
        var scanner = new DiskScanner();
        using var pause = new ScanPauseGate();
        return await scanner.ScanAsync(directory.RootPath, new Progress<ScanProgress>(), pause, CancellationToken.None);
    }

    public static FileNode Find(FileNode root, string relativePath)
    {
        var node = root;
        foreach (var name in relativePath.Split(Path.DirectorySeparatorChar))
        {
            node = node.Children.Single(child => child.Name == name);
        }

        return node;
    }

    public static ICommand NoScanCommand()
    {
        return new MvvmRelayCommand(IgnoreScanRequest);
    }

    public static (ResultsViewModel Results, NodeDeleter Deleter) CreateResults(FileNode root, IFileActionService fileActions, ViewModelTestDialogs dialogs)
    {
        var deleter = CreateDeleter(root, fileActions, dialogs);
        return (CreateResults(root, deleter, fileActions, dialogs), deleter);
    }

    public static ResultsViewModel CreateResults(FileNode root, NodeDeleter deleter, IFileActionService fileActions, ViewModelTestDialogs dialogs)
    {
        return new ResultsViewModel(root, ResultsTreeSummary.Compute(root), TimeSpan.Zero, deleter, CreateServices(fileActions, dialogs, new ViewModelTestDialogHost()));
    }

    public static NodeDeleter CreateDeleter(FileNode root, IFileActionService fileActions, ViewModelTestDialogs dialogs)
    {
        return CreateDeleter(root, fileActions, dialogs, new ViewModelTestDialogHost());
    }

    public static NodeDeleter CreateDeleter(FileNode root, IFileActionService fileActions, ViewModelTestDialogs dialogs, IShellDialogHost dialogHost)
    {
        return new NodeDeleter(root, CreateServices(fileActions, dialogs, dialogHost));
    }

    public static ResultsServices CreateServices(IFileActionService fileActions, ViewModelTestDialogs dialogs, IShellDialogHost dialogHost)
    {
        return new ResultsServices(fileActions, dialogs, dialogHost, new ViewModelTestDrives(), TimeProvider.System, NoScanCommand());
    }

    private static void IgnoreScanRequest()
    {
    }
}

/// <summary>No drives, so tests on temp folders never trigger a free-space refresh.</summary>
internal sealed class ViewModelTestDrives : IDriveService
{
    public IReadOnlyList<DriveEntry> GetDrives()
    {
        return Array.Empty<DriveEntry>();
    }
}
