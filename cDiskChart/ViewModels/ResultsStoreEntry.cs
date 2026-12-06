namespace cDiskChart.ViewModels;

/// <summary>Growth is null when no earlier scan of the same root could be compared with.</summary>
public sealed record ResultsStoreEntry(ResultsViewModel Results, ResultsViewModel? Growth, DateTimeOffset ScannedAt);
