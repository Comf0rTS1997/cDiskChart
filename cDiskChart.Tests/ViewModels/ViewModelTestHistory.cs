using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

/// <summary>Remembers scan times in memory, answers every repeat scan with a small growth tree and lists only seeded snapshots, so tests steer each outcome.</summary>
internal sealed class ViewModelTestHistory : IScanHistoryStore
{
    public const string GrowthFolderName = "Docs";
    public const long GrowthBytes = 2500;

    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    private readonly object gate = new();
    private readonly Dictionary<string, DateTimeOffset> savedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ScanHistorySavedScan> seeded = new(StringComparer.OrdinalIgnoreCase);
    private readonly ManualResetEventSlim released = new(true);
    private readonly ManualResetEventSlim snapshotsReleased = new(true);
    private readonly List<string> forgotten = new();
    private TaskCompletionSource compareStarted = CreateSignal();
    private TaskCompletionSource compareFinished = CreateSignal();

    public int CompareCalls { get; private set; }

    public int ClearCalls { get; private set; }

    public int LoadCalls { get; private set; }

    /// <summary>The root of every Forget call, in call order.</summary>
    public IReadOnlyList<string> Forgotten
    {
        get
        {
            lock (gate)
            {
                return forgotten.ToList();
            }
        }
    }

    /// <summary>Thrown by every comparison while set, as a full disk or a locked folder would.</summary>
    public Exception? CompareFailure { get; set; }

    public Exception? ClearFailure { get; set; }

    /// <summary>Thrown by every Forget while set, as a locked snapshot would.</summary>
    public Exception? ForgetFailure { get; set; }

    /// <summary>Thrown by every load while set, as a damaged or locked snapshot would.</summary>
    public Exception? LoadFailure { get; set; }

    /// <summary>A held comparison then waits for Release only, like a write that is past its last cancellation check.</summary>
    public bool IgnoresCancellation { get; set; }

    /// <summary>Completes once a comparison runs after the latest Hold, so a test can cancel exactly then.</summary>
    public Task CompareStarted => compareStarted.Task;

    /// <summary>Completes once that comparison has returned or thrown.</summary>
    public Task CompareFinished => compareFinished.Task;

    /// <summary>Call only while no comparison runs; the next one then waits for Release or cancellation.</summary>
    public void Hold()
    {
        compareStarted = CreateSignal();
        compareFinished = CreateSignal();
        released.Reset();
    }

    public void Release()
    {
        released.Set();
    }

    /// <summary>Leaves a snapshot as an earlier session would: listed, loadable as ViewModelTestMain.CreateTree, and compared against by the next scan.</summary>
    public void Seed(string rootPath, DateTimeOffset scannedAt, long? scannedBytes)
    {
        lock (gate)
        {
            var key = ResultsStore.NormalizeKey(rootPath);
            seeded[key] = new ScanHistorySavedScan(key, scannedAt, scannedBytes);
            savedAt[key] = scannedAt;
        }
    }

    /// <summary>Every load and clear then waits for ReleaseSnapshots, like a slow history folder.</summary>
    public void HoldSnapshots()
    {
        snapshotsReleased.Reset();
    }

    public void ReleaseSnapshots()
    {
        snapshotsReleased.Set();
    }

    public ScanHistoryDiff? CompareAndSave(FileNode root, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        compareStarted.TrySetResult();
        try
        {
            WaitForRelease(cancellationToken);
            return Save(root, scannedAt);
        }
        finally
        {
            compareFinished.TrySetResult();
        }
    }

    public void Clear()
    {
        snapshotsReleased.Wait();
        lock (gate)
        {
            ClearCalls++;
            if (ClearFailure is { } failure)
            {
                throw failure;
            }

            savedAt.Clear();
            seeded.Clear();
        }
    }

    public void Forget(string rootPath)
    {
        lock (gate)
        {
            forgotten.Add(rootPath);
            if (ForgetFailure is { } failure)
            {
                throw failure;
            }

            var key = ResultsStore.NormalizeKey(rootPath);
            seeded.Remove(key);
            savedAt.Remove(key);
        }
    }

    public IReadOnlyList<ScanHistorySavedScan> ListSaved()
    {
        lock (gate)
        {
            return seeded.Values.ToList();
        }
    }

    public ScanHistorySavedTree? Load(string rootPath, CancellationToken cancellationToken)
    {
        snapshotsReleased.Wait(cancellationToken);
        lock (gate)
        {
            LoadCalls++;
            if (LoadFailure is { } failure)
            {
                throw failure;
            }

            return seeded.TryGetValue(ResultsStore.NormalizeKey(rootPath), out var saved)
                ? new ScanHistorySavedTree(ViewModelTestMain.CreateTree(saved.RootPath), saved.ScannedAt)
                : null;
        }
    }

    /// <summary>The growth tree every repeat scan of rootPath gets: one new file in one folder.</summary>
    public static FileNode CreateGrowthTree(string rootPath)
    {
        var root = FileNode.CreateRoot(rootPath, modified);
        var folder = FileNode.CreateDirectory(GrowthFolderName, modified);
        root.AddChild(folder);
        folder.AddChild(FileNode.CreateFile("added.txt", GrowthBytes, modified));
        return root;
    }

    private static TaskCompletionSource CreateSignal()
    {
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void WaitForRelease(CancellationToken cancellationToken)
    {
        if (IgnoresCancellation)
        {
            released.Wait();
            return;
        }

        released.Wait(cancellationToken);
    }

    private ScanHistoryDiff? Save(FileNode root, DateTimeOffset scannedAt)
    {
        lock (gate)
        {
            CompareCalls++;
            if (CompareFailure is { } failure)
            {
                throw failure;
            }

            var key = ResultsStore.NormalizeKey(root.FullPath);
            var hadEarlierScan = savedAt.TryGetValue(key, out var previous);
            savedAt[key] = scannedAt;
            return hadEarlierScan ? new ScanHistoryDiff(CreateGrowthTree(root.FullPath), previous) : null;
        }
    }
}
