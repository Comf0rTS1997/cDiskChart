using System.Collections.Concurrent;
using System.IO;
using cDiskChart.Models;

namespace cDiskChart.Scanning;

/// <summary>One instance per scan keeps counters and the work queue private, so scans never share state.</summary>
internal sealed class ScanSession : IDisposable
{
    private const int ProgressIntervalMilliseconds = 66;
    private const long PreviewIntervalMilliseconds = 1000;
    internal const long CounterFlushThreshold = 1024;

    private readonly FileNode root;
    private readonly IProgress<ScanProgress> progress;
    private readonly ScanPauseGate pause;
    private readonly CancellationTokenSource workerCancellation;
    private readonly BlockingCollection<PendingDirectory> pendingDirectories = new(new ConcurrentQueue<PendingDirectory>());
    private readonly ScanHardLinkRegistry? hardLinks;
    private readonly Func<IScanDirectorySource> createSource;
    private readonly int workerCount;
    private readonly ScanPreviewTree preview;
    private long outstandingDirectories;
    private long scannedFiles;
    private long scannedBytes;
    private long directoriesDone;
    private long directoriesFound;
    private string currentPath;
    private long nextPreviewTick;
    private long previewedProgress = -1;

    /// <summary>Each worker gets its own source so read buffers are never shared between threads.</summary>
    public ScanSession(
        FileNode root,
        IProgress<ScanProgress> progress,
        ScanPauseGate pause,
        CancellationToken cancellationToken,
        Func<IScanDirectorySource> createSource,
        ScanHardLinkRegistry? hardLinks,
        int workerCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);
        this.root = root;
        this.progress = progress;
        this.pause = pause;
        this.createSource = createSource;
        this.hardLinks = hardLinks;
        this.workerCount = workerCount;
        workerCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        currentPath = root.FullPath;
        preview = new ScanPreviewTree(root);
    }

    /// <summary>Exposed so tests can compare a snapshot with the finished tree.</summary>
    internal ScanPreviewTree Preview => preview;

    public async Task<FileNode> RunAsync()
    {
        var token = workerCancellation.Token;
        token.ThrowIfCancellationRequested();
        outstandingDirectories = 1;
        directoriesFound = 1;
        pendingDirectories.Add(new PendingDirectory(root, root.FullPath, preview.Root), token);
        var interval = TimeSpan.FromMilliseconds(ProgressIntervalMilliseconds);
        var timer = new Timer(OnProgressTimer, null, interval, interval);
        await using (timer.ConfigureAwait(false))
        {
            // Dedicated threads: blocking directory I/O on pool threads would starve the progress timer and the app.
            var workers = new Task[workerCount];
            for (var i = 0; i < workers.Length; i++)
            {
                workers[i] = Task.Factory.StartNew(RunWorker, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }

            await Task.WhenAll(workers).ConfigureAwait(false);
        }

        AttachHardLinkGroups();
        root.AggregateSubtree();
        ReportProgress(null);
        return root;
    }

    public void Dispose()
    {
        pendingDirectories.Dispose();
        workerCancellation.Dispose();
    }

    private void RunWorker()
    {
        var token = workerCancellation.Token;
        var source = createSource();
        try
        {
            // Background mode already drops CPU below BelowNormal and I/O to very low, so the UI and foreground apps always win.
            using var backgroundMode = ScanBackgroundMode.Enter();
            while (TakeNextDirectory(token) is { } directory)
            {
                ScanDirectory(directory, source, token);
                Interlocked.Increment(ref directoriesDone);
                if (Interlocked.Decrement(ref outstandingDirectories) == 0)
                {
                    pendingDirectories.CompleteAdding();
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Stops the other workers so the scan faults instead of waiting forever.
            workerCancellation.Cancel();
            throw;
        }
    }

    // Waits before taking, so a paused worker never sits on a directory.
    private PendingDirectory? TakeNextDirectory(CancellationToken token)
    {
        pause.WaitWhilePaused(token);
        return pendingDirectories.TryTake(out var directory, Timeout.Infinite, token) ? directory : null;
    }

    private void ScanDirectory(PendingDirectory directory, IScanDirectorySource source, CancellationToken token)
    {
        Volatile.Write(ref currentPath, directory.Path);
        try
        {
            source.Read(directory.Path, token);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Path-too-long, vanished and locked directories are flagged like denied ones; partial results are kept.
            directory.Node.MarkAccessDenied();
        }

        long files = 0;
        long bytes = 0;
        var entries = source.Entries;
        directory.Node.ReserveChildren(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = entries[i];
            if (entry.IsReparsePoint && IsLink(Path.Join(directory.Path, entry.Name), entry))
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                EnqueueDirectory(directory, entry, Path.Join(directory.Path, entry.Name), token);
                continue;
            }

            var file = CreateFileNode(entry);
            directory.Node.AddChildUnordered(file);
            files++;
            bytes += file.Size;
            if (files == CounterFlushThreshold)
            {
                // Flushed first, so the progress shown while paused includes everything read so far.
                FlushCounters(ref files, ref bytes, directory.Preview);
                pause.WaitWhilePaused(token);
            }
        }

        FlushCounters(ref files, ref bytes, directory.Preview);
    }

    private void EnqueueDirectory(PendingDirectory parent, ScanEntry entry, string path, CancellationToken token)
    {
        var child = FileNode.CreateDirectory(entry.Name, entry.LastModified);
        parent.Node.AddChildUnordered(child);
        var childPreview = preview.Enter(parent.Preview, entry.Name, entry.LastModified);
        Interlocked.Increment(ref outstandingDirectories);
        Interlocked.Increment(ref directoriesFound);
        pendingDirectories.Add(new PendingDirectory(child, path, childPreview), token);
    }

    private FileNode CreateFileNode(ScanEntry entry)
    {
        // Online-only placeholders report their cloud size but occupy no local space.
        if (entry.IsCloudOnly)
        {
            return FileNode.CreateCloudOnlyFile(entry.Name, entry.LastModified);
        }

        var file = FileNode.CreateFile(entry.Name, entry.Length, entry.LastModified);
        if (hardLinks != null && !hardLinks.Register(entry.FileId, file))
        {
            // Zero now keeps live progress honest; the deterministic owner is chosen after the scan.
            file.SetHardLinkRole(false, 0);
        }

        return file;
    }

    // Runs before aggregation so owner swaps need no ancestor adjustments.
    private void AttachHardLinkGroups()
    {
        if (hardLinks == null)
        {
            return;
        }

        var treeLinks = hardLinks.BuildTreeLinks();
        if (treeLinks.GroupCount > 0)
        {
            FileNode.AttachHardLinks(root, treeLinks);
        }
    }

    private void FlushCounters(ref long files, ref long bytes, ScanPreviewFolder previewFolder)
    {
        // Every file counts, so a flush without files has no bytes either and needs no shared writes.
        if (files == 0)
        {
            return;
        }

        Interlocked.Add(ref scannedFiles, files);
        Interlocked.Add(ref scannedBytes, bytes);
        previewFolder.Add(files, bytes);
        files = 0;
        bytes = 0;
    }

    private static bool IsLink(string entryPath, ScanEntry entry)
    {
        if (entry.ReparseTag != ScanEntry.UnknownReparseTag)
        {
            return entry.HasLinkTag;
        }

        try
        {
            FileSystemInfo info = entry.IsDirectory ? new DirectoryInfo(entryPath) : new FileInfo(entryPath);

            // Cloud and dedup reparse points have no link target and still hold real data.
            return info.LinkTarget != null;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // An unreadable reparse point is skipped so it can never cause a loop or double count.
            return true;
        }
    }

    private void OnProgressTimer(object? state)
    {
        ReportProgress(TakePreviewIfDue());
    }

    // Timer callbacks can overlap, so a compare-exchange claims each slot; unchanged progress builds nothing.
    private FileNode? TakePreviewIfDue()
    {
        var now = Environment.TickCount64;
        var due = Interlocked.Read(ref nextPreviewTick);
        if (now < due || Interlocked.CompareExchange(ref nextPreviewTick, now + PreviewIntervalMilliseconds, due) != due)
        {
            return null;
        }

        // Both counts only grow, so their sum changes whenever either does.
        var progressMark = Interlocked.Read(ref scannedFiles) + Interlocked.Read(ref directoriesFound);
        if (Interlocked.Exchange(ref previewedProgress, progressMark) == progressMark)
        {
            return null;
        }

        return preview.Snapshot();
    }

    private void ReportProgress(FileNode? previewSnapshot)
    {
        progress.Report(new ScanProgress(
            Interlocked.Read(ref scannedFiles),
            Interlocked.Read(ref scannedBytes),
            Volatile.Read(ref currentPath),
            Interlocked.Read(ref directoriesDone),
            Interlocked.Read(ref directoriesFound))
        {
            Preview = previewSnapshot,
        });
    }

    // The path and the preview folder travel with the node, so workers never walk ancestors for either.
    private readonly record struct PendingDirectory(FileNode Node, string Path, ScanPreviewFolder Preview);
}
