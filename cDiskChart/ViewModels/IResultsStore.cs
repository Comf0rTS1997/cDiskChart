namespace cDiskChart.ViewModels;

/// <summary>Behind an interface so the session's kept results are injected rather than held in a static.</summary>
public interface IResultsStore
{
    /// <summary>Oldest first; only drives are kept, and their home rows show these over any saved snapshot of the same drive.</summary>
    IReadOnlyList<ResultsStoreEntry> Entries { get; }

    ResultsStoreEntry? Find(string rootPath);

    /// <summary>Replaces and disposes any earlier result for the same root, then evicts beyond the cap.</summary>
    void Keep(ResultsStoreEntry entry);

    /// <summary>Called when a kept result is shown again, so it becomes the last one evicted.</summary>
    void MarkOpened(ResultsViewModel results);

    /// <summary>Disposes every kept result and forgets it.</summary>
    void Clear();
}
