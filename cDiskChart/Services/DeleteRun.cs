using System.IO;
using System.IO.Enumeration;

namespace cDiskChart.Services;

/// <summary>One permanent delete; an explicit stack walks the folders, so very deep trees cannot overflow the call stack.</summary>
internal sealed class DeleteRun
{
    private static readonly TimeSpan reportInterval = TimeSpan.FromMilliseconds(100);

    // Hidden and system entries go too, and an unreadable folder fails loudly instead of looking empty.
    private static readonly EnumerationOptions entryOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    private readonly IProgress<DeleteProgress> progress;
    private readonly TimeProvider clock;
    private readonly CancellationToken cancellationToken;
    private readonly List<DeleteFailure> failures = new();
    private readonly HashSet<string> survivors = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> partlyDeleted = new(StringComparer.OrdinalIgnoreCase);
    private long files;
    private long bytes;
    private long lastReportTimestamp;
    private bool hasReported;
    private bool isCanceled;

    public DeleteRun(IProgress<DeleteProgress> progress, TimeProvider clock, CancellationToken cancellationToken)
    {
        this.progress = progress;
        this.clock = clock;
        this.cancellationToken = cancellationToken;
    }

    private enum Outcome
    {
        Gone,
        Kept,
        Entered,
    }

    private DeleteProgress Deleted => new(files, bytes);

    public DeleteResult Run(IReadOnlyList<string> targets)
    {
        foreach (var target in targets)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                SkipTarget(target);
                continue;
            }

            DeleteTarget(target);
        }

        progress.Report(Deleted);
        return new DeleteResult(Deleted, failures, survivors, partlyDeleted, isCanceled);
    }

    private static DeleteEntry ToEntry(ref FileSystemEntry entry)
    {
        return new DeleteEntry(entry.ToFullPath(), entry.Attributes, entry.Length);
    }

    private static string ToFullPath(ref FileSystemEntry entry)
    {
        return entry.ToFullPath();
    }

    // Junctions, symbolic links and mount points name another object, so only the link may go; cloud and dedup folders hold their own entries.
    private static bool IsLink(DeleteEntry entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        try
        {
            return new DirectoryInfo(entry.Path).LinkTarget is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unreadable reparse point counts as a link, so the walk can never follow it.
            return true;
        }
    }

    // Sets the entry's own attributes, which on a link are the link's, never its target's.
    private static bool ClearReadOnly(DeleteEntry entry)
    {
        if ((entry.Attributes & FileAttributes.ReadOnly) == 0)
        {
            return false;
        }

        File.SetAttributes(entry.Path, entry.Attributes & ~FileAttributes.ReadOnly);
        return true;
    }

    private void SkipTarget(string path)
    {
        isCanceled = true;
        if (File.Exists(path) || Directory.Exists(path))
        {
            survivors.Add(path);
        }
    }

    private void DeleteTarget(string path)
    {
        if (!TryReadTarget(path, out var target) || DeleteTree(target))
        {
            return;
        }

        survivors.Add(path);
    }

    private bool TryReadTarget(string path, out DeleteEntry target)
    {
        target = default;
        try
        {
            var attributes = File.GetAttributes(path);
            var length = (attributes & FileAttributes.Directory) != 0 ? 0 : new FileInfo(path).Length;
            target = new DeleteEntry(path, attributes, length);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Already gone, which is all the delete wanted.
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail(path, exception);
            survivors.Add(path);
            return false;
        }
    }

    /// <summary>True once the target is gone; a kept folder has recorded its survivors.</summary>
    private bool DeleteTree(DeleteEntry target)
    {
        var frames = new Stack<DeleteFrame>();
        var outcome = Start(target, frames);
        if (outcome != Outcome.Entered)
        {
            return outcome == Outcome.Gone;
        }

        while (true)
        {
            var frame = frames.Peek();
            if (cancellationToken.IsCancellationRequested)
            {
                Interrupt(frames);
                return false;
            }

            if (TryTakeNext(frame, out var entry))
            {
                if (Start(entry, frames) == Outcome.Kept)
                {
                    frame.HasSurvivors = true;
                }

                continue;
            }

            frames.Pop();
            var gone = Finish(frame);
            if (frames.Count == 0)
            {
                return gone;
            }

            frames.Peek().HasSurvivors |= !gone;
        }
    }

    private Outcome Start(DeleteEntry entry, Stack<DeleteFrame> frames)
    {
        if (entry.IsDirectory && !IsLink(entry))
        {
            return Enter(entry, frames);
        }

        return Remove(entry) ? Outcome.Gone : Outcome.Kept;
    }

    private Outcome Enter(DeleteEntry folder, Stack<DeleteFrame> frames)
    {
        IEnumerator<DeleteEntry> entries;
        try
        {
            entries = new FileSystemEnumerable<DeleteEntry>(folder.Path, ToEntry, entryOptions).GetEnumerator();
        }
        catch (DirectoryNotFoundException)
        {
            // Already gone, which is all the delete wanted.
            return Outcome.Gone;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail(folder.Path, exception);
            return Outcome.Kept;
        }

        frames.Push(new DeleteFrame(folder, entries));
        return Outcome.Entered;
    }

    private bool TryTakeNext(DeleteFrame frame, out DeleteEntry entry)
    {
        entry = default;
        try
        {
            if (frame.Entries.MoveNext())
            {
                entry = frame.Entries.Current;
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The rest of the listing is unknown, so the folder stays and Finish records what is left.
            Fail(frame.Folder.Path, exception);
            frame.HasSurvivors = true;
        }

        return false;
    }

    private bool Finish(DeleteFrame frame)
    {
        frame.Entries.Dispose();
        if (!frame.HasSurvivors && Remove(frame.Folder))
        {
            return true;
        }

        return !RecordSurvivors(frame.Folder.Path);
    }

    // Everything the cancel left unvisited is still on disk, so each open folder records what is left in it.
    private void Interrupt(Stack<DeleteFrame> frames)
    {
        isCanceled = true;
        while (frames.Count > 0)
        {
            var frame = frames.Pop();
            frame.Entries.Dispose();
            RecordSurvivors(frame.Folder.Path);
        }
    }

    /// <summary>Lists what is left rather than what went, so the result stays as small as the survivors; false if the folder is gone.</summary>
    private bool RecordSurvivors(string folderPath)
    {
        try
        {
            survivors.UnionWith(new FileSystemEnumerable<string>(folderPath, ToFullPath, entryOptions));
        }
        catch (DirectoryNotFoundException)
        {
            // Already gone, which is all the delete wanted.
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not marked partly deleted, so the folder is reported unchanged and nothing on disk leaves the view.
            Fail(folderPath, exception);
            return true;
        }

        partlyDeleted.Add(folderPath);
        return true;
    }

    /// <summary>Removes one file, link or emptied folder; true once it is gone.</summary>
    private bool Remove(DeleteEntry entry)
    {
        var clearedReadOnly = false;
        try
        {
            clearedReadOnly = ClearReadOnly(entry);
            RemoveFromDisk(entry);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Already gone, which is all the delete wanted.
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail(entry.Path, exception);
            RestoreReadOnly(entry, clearedReadOnly);
            return false;
        }

        CountFile(entry);
        return true;
    }

    // Neither call follows a link: RemoveDirectory and DeleteFile remove the link itself.
    private static void RemoveFromDisk(DeleteEntry entry)
    {
        if (entry.IsDirectory)
        {
            Directory.Delete(entry.Path);
            return;
        }

        File.Delete(entry.Path);
    }

    private void RestoreReadOnly(DeleteEntry entry, bool clearedReadOnly)
    {
        if (!clearedReadOnly)
        {
            return;
        }

        try
        {
            File.SetAttributes(entry.Path, entry.Attributes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail(entry.Path, exception);
        }
    }

    private void CountFile(DeleteEntry entry)
    {
        if (entry.IsDirectory)
        {
            return;
        }

        files++;
        bytes += entry.Length;
        ReportIfDue();
    }

    // The first file reports at once, then about ten times a second, so a dispatcher-bound sink is never flooded.
    private void ReportIfDue()
    {
        var now = clock.GetTimestamp();
        if (hasReported && clock.GetElapsedTime(lastReportTimestamp, now) < reportInterval)
        {
            return;
        }

        hasReported = true;
        lastReportTimestamp = now;
        progress.Report(Deleted);
    }

    private void Fail(string path, Exception exception)
    {
        failures.Add(new DeleteFailure(path, exception.Message));
    }

    private readonly record struct DeleteEntry(string Path, FileAttributes Attributes, long Length)
    {
        public bool IsDirectory => (Attributes & FileAttributes.Directory) != 0;
    }

    private sealed class DeleteFrame
    {
        public DeleteFrame(DeleteEntry folder, IEnumerator<DeleteEntry> entries)
        {
            Folder = folder;
            Entries = entries;
        }

        public DeleteEntry Folder { get; }

        public IEnumerator<DeleteEntry> Entries { get; }

        /// <summary>Set once anything inside must stay, so the folder is not even tried.</summary>
        public bool HasSurvivors { get; set; }
    }
}
