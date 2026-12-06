namespace cDiskChart.Services;

public interface IFileActionService
{
    /// <summary>Deletes for good, skipping the Recycle Bin; links go as links, and failures are collected rather than thrown.</summary>
    Task<DeleteResult> DeletePermanentlyAsync(IReadOnlyList<string> paths, IProgress<DeleteProgress> progress, CancellationToken cancellationToken);

    void RevealInExplorer(string path);

    void Open(string path);

    void ShowProperties(string path);

    /// <summary>The WPF clipboard needs an STA thread, so call it on the UI thread.</summary>
    void CopyPath(string path);
}
