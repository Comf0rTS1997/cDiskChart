using System.Globalization;
using System.IO;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>Owns the tree's read/write gate because only deletes and their space refresh change it.</summary>
public sealed class NodeDeleter
{
    private const string FailureTitle = "Delete";
    private const string FailureSummaryFormat = "{0:N0} item(s) could not be deleted and are still on disk:";
    private const string MoreFailuresFormat = "…and {0:N0} more.";
    private const int ListedFailureCount = 3;

    private static readonly IReadOnlyList<NodeRemoval> noRemovals = Array.Empty<NodeRemoval>();

    private readonly FileNode scanRoot;
    private readonly IFileActionService fileActions;
    private readonly IDialogService dialogs;
    private readonly IShellDialogHost dialogHost;
    private readonly TimeProvider clock;
    private int activeReaders;
    private TaskCompletionSource? readersDrained;
    private bool isBusy;

    public NodeDeleter(FileNode scanRoot, ResultsServices services)
    {
        this.scanRoot = scanRoot;
        fileActions = services.FileActions;
        dialogs = services.Dialogs;
        dialogHost = services.DialogHost;
        clock = services.Clock;
    }

    /// <summary>Lets background readers cancel early instead of delaying the change.</summary>
    public event Action? DetachPending;

    /// <summary>Always raised, even when nothing was removed, so cancelled readers can restart.</summary>
    public event Action<IReadOnlyList<NodeRemoval>>? DetachCompleted;

    /// <summary>Commands that change or re-read the whole tree check this to stay disabled meanwhile.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            isBusy = value;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Synthetic space, the scan root and already-deleted subtrees must never be deleted.</summary>
    public bool IsActionable(FileNode node)
    {
        return !node.IsSynthetic && node.Parent is not null && NodeSelection.GetTopmost(node) == scanRoot;
    }

    /// <summary>Exports read the tree off the UI thread, so they must not overlap a delete.</summary>
    public async Task<bool> RunExclusiveAsync(Func<Task> work)
    {
        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        try
        {
            await work();
            return true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Counted so a delete can wait for every read, because FileNode is not thread-safe.</summary>
    public async Task<T> ReadTreeAsync<T>(Func<T> read)
    {
        Interlocked.Increment(ref activeReaders);
        try
        {
            return await Task.Run(read);
        }
        finally
        {
            if (Interlocked.Decrement(ref activeReaders) == 0)
            {
                Volatile.Read(ref readersDrained)?.TrySetResult();
            }
        }
    }

    /// <summary>A drive-space refresh changes the tree too, so it must also wait for readers.</summary>
    public async Task WriteTreeAsync(Action write)
    {
        DetachPending?.Invoke();
        await WaitForReadersAsync();
        write();
        DetachCompleted?.Invoke(noRemovals);
    }

    /// <summary>Asks in the shell's dialog, then deletes permanently while the same dialog shows progress.</summary>
    public async Task DeleteAsync(IReadOnlyList<FileNode> nodes)
    {
        var targets = NodeSelection.WithoutNested(nodes.Where(IsActionable));
        if (targets.Count == 0 || IsBusy)
        {
            return;
        }

        using var dialog = new DeleteDialogViewModel(targets, clock);
        if (!dialogHost.TryShow(dialog))
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (await dialog.Confirmation)
            {
                await DeleteConfirmedAsync(targets, dialog);
            }
        }
        finally
        {
            dialogHost.Close(dialog);
            IsBusy = false;
        }
    }

    /// <summary>Walks only into folders the run partly emptied, so a full delete costs one lookup per target.</summary>
    public static List<FileNode> FindGone(IReadOnlyList<FileNode> targets, DeleteResult result)
    {
        var gone = new List<FileNode>();
        var pending = new Stack<(FileNode Node, string Path)>(targets.Select(node => (node, node.FullPath)));
        while (pending.Count > 0)
        {
            var (node, path) = pending.Pop();
            if (!result.Survivors.Contains(path))
            {
                gone.Add(node);
                continue;
            }

            if (!result.PartlyDeleted.Contains(path))
            {
                continue;
            }

            foreach (var child in node.Children)
            {
                pending.Push((child, Path.Join(path, child.Name)));
            }
        }

        return gone;
    }

    /// <summary>Keeps each former parent, because Detach clears it and the totals caches need it.</summary>
    public static List<NodeRemoval> DetachAll(IEnumerable<FileNode> nodes)
    {
        var removed = new List<NodeRemoval>();

        // Siblings leave together, so a partly deleted folder of a million files is one pass, not a million.
        foreach (var siblings in nodes.Where(node => node.Parent is not null).GroupBy(node => node.Parent!))
        {
            var leaving = siblings.ToHashSet();
            siblings.Key.DetachChildren(leaving);
            removed.AddRange(leaving.Select(node => new NodeRemoval(node, siblings.Key)));
        }

        return removed;
    }

    private async Task DeleteConfirmedAsync(IReadOnlyList<FileNode> targets, DeleteDialogViewModel dialog)
    {
        var paths = targets.Select(node => node.FullPath).ToList();
        var progress = new Progress<DeleteProgress>(dialog.Report);
        var result = await fileActions.DeletePermanentlyAsync(paths, progress, dialog.Cancellation);

        // Survivors are tracked rather than every node re-checked, as a cancel in a huge folder would stat each unvisited node.
        var gone = await ReadTreeAsync(() => FindGone(targets, result));
        DetachPending?.Invoke();
        await WaitForReadersAsync();
        var removed = DetachAll(gone);
        DetachCompleted?.Invoke(removed);

        // Closed first, so the failure report never sits behind a finished dialog.
        dialogHost.Close(dialog);
        if (result.Failures.Count > 0)
        {
            dialogs.ShowError(FailureTitle, DescribeFailures(result.Failures));
        }
    }

    // Loops because a new read may start while the continuation is queued; the detach that follows is synchronous.
    private async Task WaitForReadersAsync()
    {
        while (true)
        {
            var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // The full fence publishes the signal before the count is read, so no finishing reader is missed.
            Interlocked.Exchange(ref readersDrained, drained);
            if (Volatile.Read(ref activeReaders) == 0)
            {
                return;
            }

            await drained.Task;
        }
    }

    // A count and the first few paths fit a message box; the first reason stands for the rest.
    private static string DescribeFailures(IReadOnlyList<DeleteFailure> failures)
    {
        var paths = failures.Select(failure => failure.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var lines = new List<string> { string.Format(CultureInfo.CurrentCulture, FailureSummaryFormat, paths.Count) };
        lines.AddRange(paths.Take(ListedFailureCount));
        if (paths.Count > ListedFailureCount)
        {
            lines.Add(string.Format(CultureInfo.CurrentCulture, MoreFailuresFormat, paths.Count - ListedFailureCount));
        }

        lines.Add(string.Empty);
        lines.Add(failures[0].Message);
        return string.Join(Environment.NewLine, lines);
    }
}
