using cDiskChart.Models;

namespace cDiskChart.ViewModels;

/// <summary>Keeps the former parent because Detach clears it and the cached totals need it.</summary>
public sealed record NodeRemoval(FileNode Node, FileNode FormerParent);
