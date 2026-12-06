using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace cDiskChart.Services;

public sealed class FileActionService : IFileActionService
{
    private const string ExplorerExecutable = "explorer.exe";

    private readonly TimeProvider clock;

    public FileActionService(TimeProvider clock)
    {
        this.clock = clock;
    }

    public Task<DeleteResult> DeletePermanentlyAsync(IReadOnlyList<string> paths, IProgress<DeleteProgress> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(progress);
        foreach (var path in paths)
        {
            EnsureDeletable(path);
        }

        var run = new DeleteRun(progress, clock, cancellationToken);

        // Its own thread, since blocking file-system calls would hold a pool thread for the whole run; a cancel still yields a result.
        return Task.Factory.StartNew(() => run.Run(paths), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public void RevealInExplorer(string path)
    {
        EnsureFullyQualified(path);
        Process.Start(ExplorerExecutable, $"/select,\"{path}\"")?.Dispose();
    }

    public void Open(string path)
    {
        EnsureFullyQualified(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    public void ShowProperties(string path)
    {
        EnsureFullyQualified(path);
        if (!FileActionNativeMethods.ShObjectProperties(IntPtr.Zero, FileActionNativeMethods.ShellObjectFilePath, path, null))
        {
            throw new Win32Exception($"Could not show properties for '{path}'.");
        }
    }

    public void CopyPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Clipboard.SetText(path);
    }

    // A volume root is never a delete target, so a bad caller can never wipe a whole drive.
    private static void EnsureDeletable(string path)
    {
        EnsureFullyQualified(path);
        if (string.Equals(Path.TrimEndingDirectorySeparator(path), Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path)!), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Path '{path}' is a volume root and cannot be deleted.", nameof(path));
        }
    }

    private static void EnsureFullyQualified(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"Path '{path}' must be fully qualified.", nameof(path));
        }
    }
}
