namespace cDiskChart.Services;

/// <summary>Lists only what survived, so a delete of millions of files still returns a small result.</summary>
/// <param name="Deleted">Files and bytes removed, as last reported.</param>
/// <param name="Failures">Entries that could not be removed or listed, in the order they failed.</param>
/// <param name="Survivors">Every target still on disk and everything left in a partly deleted folder; anything else under the targets is gone.</param>
/// <param name="PartlyDeleted">Folders the run went into but could not remove; only their survivors are still on disk.</param>
/// <param name="IsCanceled">True when a cancel left part of the targets unvisited.</param>
public sealed record DeleteResult(
    DeleteProgress Deleted,
    IReadOnlyList<DeleteFailure> Failures,
    IReadOnlySet<string> Survivors,
    IReadOnlySet<string> PartlyDeleted,
    bool IsCanceled);
