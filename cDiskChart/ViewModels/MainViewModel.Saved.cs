using System.IO;
using System.Windows.Input;
using cDiskChart.History;

namespace cDiskChart.ViewModels;

/// <summary>Split out so reopening a scan saved by an earlier session reads apart from scanning.</summary>
public sealed partial class MainViewModel
{
    private const string SavedNotOpenedTitle = "Saved scan not opened";

    private bool isOpeningSaved;

    /// <summary>A location home lists no snapshot for is scanned at once, so its row shows progress without a wait.</summary>
    private Task OpenSavedOrScanAsync(string path)
    {
        return Start.FindSaved(path) is { } saved ? OpenSavedAsync(saved.RootPath) : ScanAsync(path);
    }

    private async Task OpenSavedAsync(string rootPath)
    {
        ResultsStoreEntry? entry;
        BeginOpeningSaved(rootPath);
        try
        {
            entry = await LoadSavedEntryAsync(rootPath);
        }
        catch (Exception exception) when (IsUnreadableSnapshot(exception))
        {
            EndOpeningSaved();
            dialogs.ShowError(SavedNotOpenedTitle, exception.Message);
            return;
        }
        finally
        {
            // Any other failure also ends the opening, then propagates to the app-level error handler.
            EndOpeningSaved();
        }

        // Deleted since home listed it, so only a new scan can show the location.
        if (entry is null)
        {
            await ScanAsync(rootPath);
            return;
        }

        store.Keep(entry);
        ShowResults(entry);
    }

    /// <summary>Home stays shown while the snapshot is rebuilt, and nothing may scan, open or clear history meanwhile.</summary>
    private void BeginOpeningSaved(string rootPath)
    {
        isOpeningSaved = true;
        if (currentScreen != Start)
        {
            ShowStart();
        }

        Start.AttachOpening(rootPath);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Safe to call more than once, so every way out of an opening can use it.</summary>
    private void EndOpeningSaved()
    {
        isOpeningSaved = false;
        Start.DetachOpening();
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task<ResultsStoreEntry?> LoadSavedEntryAsync(string rootPath)
    {
        // A clear asked for earlier must finish first, or this could show a scan the user chose to forget.
        await historyClear;

        // Rebuilding a large snapshot takes seconds, so it stays off the UI thread.
        var saved = await Task.Run(() => history.Load(rootPath, CancellationToken.None));
        if (saved is null)
        {
            return null;
        }

        // The tree is not shared with any view yet, so its totals are safe to compute on the pool.
        var root = saved.Root;
        await AddDriveSpaceIfDriveRootAsync(root, CancellationToken.None);
        var summary = await Task.Run(() => ResultsTreeSummary.Compute(root));
        var results = new ResultsViewModel(root, summary, saved.ScannedAt, CreateDeleter(root), resultsServices);
        return new ResultsStoreEntry(results, null, saved.ScannedAt);
    }

    private static bool IsUnreadableSnapshot(Exception exception)
    {
        return ScanHistoryFormat.IsDamagedSnapshot(exception) || exception is IOException or UnauthorizedAccessException;
    }
}
