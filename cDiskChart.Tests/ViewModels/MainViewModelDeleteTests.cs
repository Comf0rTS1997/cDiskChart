using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class MainViewModelDeleteTests
{
    private const string FolderPath = @"X:\Data";

    private readonly ViewModelTestScanner scanner = new();
    private readonly ViewModelTestDialogs dialogs = new();
    private readonly ViewModelTestClock clock = new();
    private readonly TaskCompletionSource<CancellationToken> deleteStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource finishDelete = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ViewModelTestFileActions? fileActions;

    [Fact]
    public async Task DeleteShortcut_AsksInTheShellDialog_AndEscDeclines()
    {
        var (main, results) = await CreateResultsAsync();
        var docs = Find(results, "Docs");
        results.SelectedNode = docs;

        main.DeleteSelectionCommand.Execute(null);
        var asked = main.Dialog;
        var screenEnabled = main.RescanCommand.CanExecute(null);
        main.EscapeCommand.Execute(null);
        await LastDelete(results);

        Assert.IsType<DeleteDialogViewModel>(asked);
        Assert.False(screenEnabled);
        Assert.Null(main.Dialog);
        Assert.Equal(0, fileActions!.DeleteCalls);
        Assert.Equal(0, dialogs.ConfirmCalls);
        Assert.Same(results.Root, docs.Parent);
        Assert.False(results.IsBusy);
    }

    [Fact]
    public async Task RowAction_AsksInTheShellDialog()
    {
        var (main, results) = await CreateResultsAsync();

        results.Actions.DeleteCommand.Execute(Find(results, "Media"));

        Assert.IsType<DeleteDialogViewModel>(main.Dialog);
        main.CloseDialogCommand.Execute(null);
        await LastDelete(results);
        Assert.Null(main.Dialog);
    }

    [Fact]
    public async Task CollectorDeleteAll_AsksInTheShellDialog()
    {
        var (main, results) = await CreateResultsAsync();
        results.Collector.Add(Find(results, "Media"));

        results.Collector.DeleteAllCommand.Execute(null);

        Assert.IsType<DeleteDialogViewModel>(main.Dialog);
        main.EscapeCommand.Execute(null);
        await ((MvvmAsyncCommand)results.Collector.DeleteAllCommand).LastRun;
        Assert.Null(main.Dialog);
    }

    [Fact]
    public async Task Escape_WhileDeleting_CancelsAndTheDialogClosesWhenTheRunEnds()
    {
        var (main, results) = await CreateResultsAsync();
        var docs = Find(results, "Docs");
        results.SelectedNode = docs;
        main.DeleteSelectionCommand.Execute(null);
        var dialog = Assert.IsType<DeleteDialogViewModel>(main.Dialog);

        dialog.DestructiveCommand!.Execute(null);
        var token = await deleteStarted.Task;
        main.EscapeCommand.Execute(null);
        var openWhileStopping = main.Dialog;
        finishDelete.SetResult();
        await LastDelete(results);

        Assert.True(token.IsCancellationRequested);
        Assert.Same(dialog, openWhileStopping);
        Assert.Null(main.Dialog);
        Assert.Same(results.Root, docs.Parent);
        Assert.Empty(dialogs.Errors);
        Assert.False(results.IsBusy);
    }

    private static FileNode Find(ResultsViewModel results, string name)
    {
        return results.Root.Children.Single(child => child.Name == name);
    }

    private static Task LastDelete(ResultsViewModel results)
    {
        return ((MvvmAsyncCommand)results.Actions.DeleteCommand).LastRun;
    }

    // Waits for the test, then reports every target kept, as a run cancelled before its first file would.
    private async Task<DeleteResult> DeleteUntilReleasedAsync(IReadOnlyList<string> paths, IProgress<DeleteProgress> progress, CancellationToken cancellationToken)
    {
        deleteStarted.SetResult(cancellationToken);
        await finishDelete.Task;
        return ViewModelTestDeletes.Partly(paths, Array.Empty<string>(), Array.Empty<DeleteFailure>(), true);
    }

    private async Task<(MainViewModel Main, ResultsViewModel Results)> CreateResultsAsync()
    {
        fileActions = new ViewModelTestFileActions(DeleteUntilReleasedAsync);
        var main = ViewModelTestMain.Create(scanner, dialogs, new ViewModelTestDrives(), new ResultsStore(), new ViewModelTestHistory(), clock, new ViewModelTestTheme(), new ViewModelTestElevation(), fileActions);
        await main.Start.RefreshTask;
        main.OpenPathCommand.Execute(FolderPath);
        scanner.Complete(ViewModelTestMain.CreateTree(FolderPath));
        await main.ScanTask;
        return (main, Assert.IsType<ResultsViewModel>(main.CurrentScreen));
    }
}
