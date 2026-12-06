using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsViewModelTests
{
    private const int FileLength = 1000;
    private const string SkippedMarker = "skipped";

    [Fact]
    public async Task Delete_OfCurrentFolderBranch_ReanchorsToDeepestSurvivingBreadcrumb()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var deleted = ViewModelTestTree.Find(root, Path.Combine("Parent", "Deleted"));
        var deepest = ViewModelTestTree.Find(root, Path.Combine("Parent", "Deleted", "Deepest"));
        results.NavigateToCommand.Execute(parent);
        results.NavigateToCommand.Execute(deleted);
        results.NavigateToCommand.Execute(deepest);

        await deleter.DeleteAsync(new[] { deleted });

        Assert.Same(parent, results.CurrentNode);
        Assert.Equal(new[] { root, parent }, results.Breadcrumbs.Select(crumb => crumb.Node));
        Assert.DoesNotContain(results.Items, row => row.Node == deleted);
    }

    [Fact]
    public async Task Back_AfterReanchor_MovesToAnEarlierFolderInsteadOfStaying()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var deleted = ViewModelTestTree.Find(root, Path.Combine("Parent", "Deleted"));
        results.NavigateToCommand.Execute(parent);
        results.NavigateToCommand.Execute(deleted);

        await deleter.DeleteAsync(new[] { deleted });
        results.BackCommand.Execute(null);

        Assert.Same(root, results.CurrentNode);
    }

    [Fact]
    public async Task Navigation_ClearsSelectionThatIsNotInsideTheNewFolder()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var sibling = ViewModelTestTree.Find(root, "Sibling");
        var keptFile = ViewModelTestTree.Find(root, Path.Combine("Parent", "kept.txt"));
        results.NavigateToCommand.Execute(parent);
        results.SelectedNode = keptFile;

        results.BackCommand.Execute(null);
        Assert.Same(keptFile, results.SelectedNode);

        results.NavigateToCommand.Execute(sibling);
        Assert.Null(results.SelectedNode);
        Assert.False(results.AddSelectedToCollectorCommand.CanExecute(null));
        Assert.Contains(sibling.FullPath, results.InfoText);
    }

    [Fact]
    public async Task NavigateUp_SelectsTheFolderJustLeft()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        results.NavigateToCommand.Execute(parent);

        results.NavigateUpCommand.Execute(null);

        Assert.Same(root, results.CurrentNode);
        Assert.Same(parent, results.SelectedNode);
        Assert.Same(parent, results.SelectedItem?.Node);
    }

    [Fact]
    public async Task SelectedNode_NeverEqualsTheFolderBeingViewed()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());

        results.SelectedNode = root;

        Assert.Null(results.SelectedNode);
    }

    [Fact]
    public async Task OpenItem_OnDirectorySearchHit_ShowsTheHitAsARowInsideItsParent()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var hit = ViewModelTestTree.Find(root, Path.Combine("Parent", "Deleted"));
        results.ToggleCategoryCommand.Execute(results.Legend.First());
        await results.SearchTask;

        results.OpenItemCommand.Execute(new ResultsItemViewModel(hit, root, results.Actions, true));

        Assert.False(results.IsFiltered);
        Assert.Same(parent, results.CurrentNode);
        Assert.Same(hit, results.SelectedNode);
        Assert.Same(hit, results.SelectedItem?.Node);
        Assert.NotSame(results.CurrentNode, results.SelectedNode);
    }

    [Fact]
    public async Task ToggleCategory_RaisesExportLabelChangeAtOnce()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var changed = new List<string?>();
        results.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        results.ToggleCategoryCommand.Execute(results.Legend.First());

        Assert.Contains(nameof(ResultsViewModel.ExportLabel), changed);
        Assert.Contains(nameof(ResultsViewModel.ExportDescription), changed);
        Assert.Equal(ResultsText.ExportMatchesLabel, results.ExportLabel);
    }

    [Fact]
    public async Task ToggleCategory_NamesTheCategoryInTheLegendTitleUntilToggledOff()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var chip = results.Legend.First();
        var changed = new List<string?>();
        results.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        results.ToggleCategoryCommand.Execute(chip);
        var filteredTitle = results.LegendTitle;
        results.ToggleCategoryCommand.Execute(chip);

        Assert.Contains(nameof(ResultsViewModel.LegendTitle), changed);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture, ResultsText.LegendTitleFilteredFormat, FileCategoryInfo.GetDisplayName(chip.Category)), filteredTitle);
        Assert.Equal(ResultsText.LegendTitle, results.LegendTitle);
    }

    [Fact]
    public async Task Delete_ThatRemovesNothing_RestartsTheSearchItCancelled()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var dialogs = new ViewModelTestDialogs();
        var fileActions = new ViewModelTestFileActions(KeepEverything);
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs);
        ResultsViewModel? results = null;

        // Subscribed before the view model, so the search starts right before DetachPending cancels it.
        deleter.DetachPending += () => results!.ToggleCategoryCommand.Execute(results.Legend.First());
        results = ViewModelTestTree.CreateResults(root, deleter, fileActions, dialogs);
        var kept = ViewModelTestTree.Find(root, Path.Combine("Parent", "kept.txt"));

        await deleter.DeleteAsync(new[] { kept });
        await results.SearchTask;

        Assert.True(results.IsFiltered);
        Assert.NotEqual(ResultsText.SearchingTitle, results.ListTitle);
        Assert.NotEmpty(results.Items);
        Assert.Same(ViewModelTestTree.Find(root, "Parent"), kept.Parent);
    }

    [Fact]
    public async Task OpenItem_OnSearchHitInTheViewedFolder_StaysAndSelectsIt()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, _) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        results.SearchText = "parent";
        results.ApplySearchText();
        await results.SearchTask;
        var hitRow = Assert.Single(results.Items, row => row.Node == parent);

        results.OpenItemCommand.Execute(hitRow);

        Assert.False(results.IsFiltered);
        Assert.Same(root, results.CurrentNode);
        Assert.Same(parent, results.SelectedNode);
        Assert.Same(parent, results.SelectedItem?.Node);
    }

    [Fact]
    public async Task Delete_LowersCachedLegendTotalsOfEveryAncestorByTheDeletedSize()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var deleted = ViewModelTestTree.Find(root, Path.Combine("Parent", "Deleted"));
        var deletedSize = deleted.Size;
        var rootBefore = DocumentsTotal(results);
        results.NavigateToCommand.Execute(parent);
        await results.LegendTask;
        var parentBefore = DocumentsTotal(results);

        await deleter.DeleteAsync(new[] { deleted });

        Assert.Equal(parentBefore - deletedSize, DocumentsTotal(results));
        results.NavigateUpCommand.Execute(null);
        Assert.Equal(rootBefore - deletedSize, DocumentsTotal(results));
        await results.LegendTask;
    }

    [Fact]
    public async Task Delete_PartlyDone_KeepsTheViewOnTheSurvivingFolderAndLowersTotalsByWhatWent()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        var parent = ViewModelTestTree.Find(root, "Parent");
        var kept = ViewModelTestTree.Find(root, Path.Combine("Parent", "kept.txt"));
        var rootBefore = DocumentsTotal(results);
        results.NavigateToCommand.Execute(parent);
        await results.LegendTask;
        var parentBefore = DocumentsTotal(results);

        using (new FileStream(kept.FullPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await deleter.DeleteAsync(new[] { parent });
        }

        Assert.Same(parent, results.CurrentNode);
        Assert.Equal(new[] { kept }, results.Items.Select(row => row.Node));
        Assert.Equal(parentBefore - FileLength, DocumentsTotal(results));
        results.NavigateUpCommand.Execute(null);
        Assert.Equal(rootBefore - FileLength, DocumentsTotal(results));
        await results.LegendTask;
    }

    [Fact]
    public async Task Delete_OfAnUnreadableFolder_RemovesTheSkippedNoteFromTheStatus()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var sibling = ViewModelTestTree.Find(root, "Sibling");
        sibling.MarkAccessDenied();
        var (results, deleter) = ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs());
        Assert.Contains(SkippedMarker, results.StatusText);

        await deleter.DeleteAsync(new[] { sibling });

        Assert.DoesNotContain(SkippedMarker, results.StatusText);
    }

    private static long DocumentsTotal(ResultsViewModel results)
    {
        return results.Legend.Single(chip => chip.Category == FileCategory.Documents).Total;
    }

    private static Task<DeleteResult> KeepEverything(IReadOnlyList<string> paths, IProgress<DeleteProgress> progress, CancellationToken cancellationToken)
    {
        return Task.FromResult(ViewModelTestDeletes.Partly(paths, Array.Empty<string>(), Array.Empty<DeleteFailure>(), false));
    }

    private static ScanTestDirectory CreateDirectory()
    {
        var directory = new ScanTestDirectory();
        directory.CreateFile(Path.Combine("Parent", "kept.txt"), FileLength);
        directory.CreateFile(Path.Combine("Parent", "Deleted", "Deepest", "inner.txt"), FileLength);
        directory.CreateFile(Path.Combine("Sibling", "other.txt"), FileLength);
        return directory;
    }
}
