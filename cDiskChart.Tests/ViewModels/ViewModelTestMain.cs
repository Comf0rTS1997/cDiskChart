using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.Scanning;
using cDiskChart.Services;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

/// <summary>Each scan waits for the test to finish it, so cancel and failure paths run step by step.</summary>
internal sealed class ViewModelTestScanner : IDiskScanner
{
    private readonly List<TaskCompletionSource<FileNode>> pending = new();

    public int Calls { get; private set; }

    public IProgress<ScanProgress>? LastProgress { get; private set; }

    public ScanPauseGate? LastPause { get; private set; }

    public Task<FileNode> ScanAsync(string path, IProgress<ScanProgress> progress, ScanPauseGate pause, CancellationToken ct)
    {
        Calls++;
        LastProgress = progress;
        LastPause = pause;
        var completion = new TaskCompletionSource<FileNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        ct.Register(() => completion.TrySetCanceled(ct));
        pending.Add(completion);
        return completion.Task;
    }

    public void Complete(FileNode root)
    {
        pending[^1].SetResult(root);
    }

    public void Fail(Exception failure)
    {
        pending[^1].SetException(failure);
    }
}

/// <summary>A movable clock so "Scanned 5 min ago" and refresh throttling can be asserted exactly.</summary>
internal sealed class ViewModelTestClock : TimeProvider
{
    private DateTimeOffset now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        return now;
    }

    public override long GetTimestamp()
    {
        return now.UtcTicks;
    }

    public void Advance(TimeSpan by)
    {
        now += by;
    }
}

internal sealed class ViewModelTestFixedDrives : IDriveService
{
    private const char FirstLetter = 'M';
    private const string RootSuffix = @":\";
    private const string Label = "Data";
    private const string DriveType = "Fixed";

    private readonly IReadOnlyList<DriveEntry> drives;

    public ViewModelTestFixedDrives(IReadOnlyList<DriveEntry> drives)
    {
        this.drives = drives;
    }

    /// <summary>Alike drives M:\, N:\ and on, so a test can fill the store with drives only.</summary>
    public static ViewModelTestFixedDrives Lettered(int count, long total, long free)
    {
        var drives = Enumerable.Range(0, count)
            .Select(index => new DriveEntry((char)(FirstLetter + index) + RootSuffix, Label, total, free, DriveType))
            .ToList();
        return new ViewModelTestFixedDrives(drives);
    }

    public IReadOnlyList<DriveEntry> GetDrives()
    {
        return drives;
    }
}

internal sealed class ViewModelTestTheme : IThemeService
{
    public ShellThemeMode Mode { get; private set; } = ShellThemeMode.System;

    public void SetMode(ShellThemeMode mode)
    {
        Mode = mode;
    }
}

/// <summary>Elevated by default, so only the notice tests see the not-elevated home screen.</summary>
internal sealed class ViewModelTestElevation : IElevationService
{
    public bool IsElevated { get; init; } = true;

    public int RestartCalls { get; private set; }

    public bool TryRestartElevated()
    {
        RestartCalls++;
        return false;
    }
}

/// <summary>Builds the main view model with fakes only, so no test reaches a real drive or dialog.</summary>
internal static class ViewModelTestMain
{
    public static MainViewModel Create(IDiskScanner scanner, ViewModelTestDialogs dialogs, IDriveService drives, IResultsStore store, TimeProvider clock)
    {
        return Create(scanner, dialogs, drives, store, new ViewModelTestHistory(), clock, new ViewModelTestTheme());
    }

    public static MainViewModel Create(IDiskScanner scanner, ViewModelTestDialogs dialogs, IDriveService drives, IResultsStore store, TimeProvider clock, IThemeService theme)
    {
        return Create(scanner, dialogs, drives, store, new ViewModelTestHistory(), clock, theme);
    }

    public static MainViewModel Create(IDiskScanner scanner, ViewModelTestDialogs dialogs, IDriveService drives, IResultsStore store, IScanHistoryStore history, TimeProvider clock)
    {
        return Create(scanner, dialogs, drives, store, history, clock, new ViewModelTestTheme());
    }

    public static MainViewModel Create(
        IDiskScanner scanner,
        ViewModelTestDialogs dialogs,
        IDriveService drives,
        IResultsStore store,
        IScanHistoryStore history,
        TimeProvider clock,
        IThemeService theme)
    {
        return Create(scanner, dialogs, drives, store, history, clock, theme, new ViewModelTestElevation());
    }

    public static MainViewModel Create(
        IDiskScanner scanner,
        ViewModelTestDialogs dialogs,
        IDriveService drives,
        IResultsStore store,
        IScanHistoryStore history,
        TimeProvider clock,
        IThemeService theme,
        IElevationService elevation)
    {
        // The trees here only exist in memory, so the delete must never reach the disk.
        return Create(scanner, dialogs, drives, store, history, clock, theme, elevation, ViewModelTestFileActions.PretendingToDelete());
    }

    public static MainViewModel Create(
        IDiskScanner scanner,
        ViewModelTestDialogs dialogs,
        IDriveService drives,
        IResultsStore store,
        IScanHistoryStore history,
        TimeProvider clock,
        IThemeService theme,
        IElevationService elevation,
        IFileActionService fileActions)
    {
        return new MainViewModel(
            drives,
            scanner,
            fileActions,
            new CsvExportService(),
            dialogs,
            theme,
            elevation,
            store,
            history,
            clock);
    }

    /// <summary>In memory only: the paths are never read from disk.</summary>
    public static FileNode CreateTree(string rootPath)
    {
        var modified = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);
        var root = FileNode.CreateRoot(rootPath, modified);
        var docs = FileNode.CreateDirectory("Docs", modified);
        var media = FileNode.CreateDirectory("Media", modified);
        root.AddChild(docs);
        root.AddChild(media);
        docs.AddChild(FileNode.CreateFile("report.pdf", 4000, modified));
        docs.AddChild(FileNode.CreateFile("notes.txt", 1000, modified));
        media.AddChild(FileNode.CreateFile("clip.mp4", 9000, modified));
        return root;
    }
}
