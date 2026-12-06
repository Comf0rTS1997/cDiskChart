using System.IO;

namespace cDiskChart.ViewModels;

/// <summary>A small LRU: the result on screen is always the most recently kept or opened, so it is never evicted.</summary>
public sealed class ResultsStore : IResultsStore
{
    // A kept tree can hold millions of nodes, so only the few most recently opened stay in memory.
    public const int Capacity = 4;

    private readonly List<string> order = new();
    private readonly List<string> recency = new();
    private readonly Dictionary<string, ResultsStoreEntry> entries = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ResultsStoreEntry> Entries => order.Select(key => entries[key]).ToList();

    public ResultsStoreEntry? Find(string rootPath)
    {
        return entries.GetValueOrDefault(NormalizeKey(rootPath));
    }

    public void Keep(ResultsStoreEntry entry)
    {
        var key = NormalizeKey(entry.Results.Root.FullPath);
        if (entries.TryGetValue(key, out var replaced))
        {
            DisposeReplaced(replaced, entry);
        }
        else
        {
            order.Add(key);
        }

        entries[key] = entry;
        Touch(key);
        EvictBeyondCapacity(key);
    }

    public void MarkOpened(ResultsViewModel results)
    {
        var key = NormalizeKey(results.Root.FullPath);
        if (entries.ContainsKey(key))
        {
            Touch(key);
        }
    }

    public void Clear()
    {
        // Forgotten before disposal, so a failing Dispose can never leave a disposed result findable.
        var cleared = entries.Values.ToList();
        entries.Clear();
        order.Clear();
        recency.Clear();
        foreach (var entry in cleared)
        {
            Dispose(entry);
        }
    }

    /// <summary>"C:\Data\" and "c:\data" are the same place, so both must find the same result.</summary>
    public static string NormalizeKey(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    /// <summary>Decided by the path alone, so an unplugged removable drive still counts as a drive.</summary>
    public static bool IsDriveRoot(string path)
    {
        // A bare "C:" would resolve to the process's folder on C, yet as a scan root it can only mean the drive.
        var fullPath = Path.IsPathFullyQualified(path) ? NormalizeKey(path) : Path.TrimEndingDirectorySeparator(path);
        var volumeRoot = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(fullPath.AsSpan()));
        return !volumeRoot.IsEmpty && fullPath.AsSpan().Equals(volumeRoot, StringComparison.OrdinalIgnoreCase);
    }

    private void Touch(string key)
    {
        recency.Remove(key);
        recency.Add(key);
    }

    private void EvictBeyondCapacity(string keptKey)
    {
        while (recency.Count > Capacity)
        {
            var oldest = recency.First(key => key != keptKey);
            recency.Remove(oldest);
            order.Remove(oldest);
            entries.Remove(oldest, out var evicted);
            Dispose(evicted!);
        }
    }

    private static void Dispose(ResultsStoreEntry entry)
    {
        entry.Results.Dispose();
        entry.Growth?.Dispose();
    }

    // Keeping the same view model again must not dispose the one that stays.
    private static void DisposeReplaced(ResultsStoreEntry replaced, ResultsStoreEntry replacement)
    {
        if (replaced.Results != replacement.Results)
        {
            replaced.Results.Dispose();
        }

        if (replaced.Growth is { } growth && growth != replacement.Growth)
        {
            growth.Dispose();
        }
    }
}
