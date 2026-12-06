using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsViewModelExportTests
{
    private const int FileLength = 1000;
    private const int ManyFileLength = 10;
    private const int MoreThanTheListShows = 600;
    private const string TargetPath = @"C:\export\view.csv";

    [Fact]
    public async Task Export_WithoutFilter_WritesTheCurrentFolderTree()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var results = CreateResults(root);
        var exporter = new RecordingExporter();
        var folder = ViewModelTestTree.Find(root, "Docs");
        results.NavigateToCommand.Execute(folder);

        var written = await results.ExportAsync(exporter, TargetPath);

        Assert.NotNull(written);
        Assert.Same(folder, exporter.ExportedRoot);
        Assert.Null(exporter.ExportedNodes);
        Assert.Equal(ResultsText.ExportFolderLabel, results.ExportLabel);
    }

    [Fact]
    public async Task Export_WithCategoryFilter_WritesEveryMatchScopedToTheViewedFolder()
    {
        using var directory = CreateDirectory();
        var root = await ViewModelTestTree.ScanAsync(directory);
        var results = CreateResults(root);
        var exporter = new RecordingExporter();
        var documents = results.Legend.Single(chip => chip.Category == FileCategory.Documents);
        results.ToggleCategoryCommand.Execute(documents);

        var written = await results.ExportAsync(exporter, TargetPath);

        Assert.NotNull(written);
        Assert.Null(exporter.ExportedRoot);
        Assert.Same(root, exporter.ExportedScope);
        Assert.Equal(new[] { "notes.txt", "report.pdf" }, exporter.ExportedNodes!.Select(node => node.Name).Order());
        Assert.Equal(ResultsText.ExportMatchesLabel, results.ExportLabel);
    }

    [Fact]
    public async Task Export_WithFilter_IsNotCappedLikeTheList()
    {
        using var directory = new ScanTestDirectory();
        for (var index = 0; index < MoreThanTheListShows; index++)
        {
            directory.CreateFile(Path.Combine("Many", $"note{index}.txt"), ManyFileLength);
        }

        var root = await ViewModelTestTree.ScanAsync(directory);
        var results = CreateResults(root);
        var exporter = new RecordingExporter();
        results.ToggleCategoryCommand.Execute(results.Legend.Single(chip => chip.Category == FileCategory.Documents));
        await results.SearchTask;

        await results.ExportAsync(exporter, TargetPath);

        Assert.True(results.Items.Count < MoreThanTheListShows);
        Assert.Equal(MoreThanTheListShows, exporter.ExportedNodes!.Count);
    }

    private static ResultsViewModel CreateResults(FileNode root)
    {
        var dialogs = new ViewModelTestDialogs();
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        return ViewModelTestTree.CreateResults(root, fileActions, dialogs).Results;
    }

    private static ScanTestDirectory CreateDirectory()
    {
        var directory = new ScanTestDirectory();
        directory.CreateFile(Path.Combine("Docs", "report.pdf"), FileLength);
        directory.CreateFile(Path.Combine("Docs", "Deep", "notes.txt"), FileLength);
        directory.CreateFile(Path.Combine("Media", "clip.mp4"), FileLength);
        return directory;
    }

    private sealed class RecordingExporter : ICsvExportService
    {
        public FileNode? ExportedRoot { get; private set; }

        public FileNode? ExportedScope { get; private set; }

        public IReadOnlyList<FileNode>? ExportedNodes { get; private set; }

        public void Export(FileNode root, string filePath)
        {
            ExportedRoot = root;
        }

        public void Export(IEnumerable<FileNode> nodes, string filePath)
        {
            ExportedNodes = nodes.ToList();
        }

        public void Export(FileNode scope, IEnumerable<FileNode> nodes, string filePath)
        {
            ExportedScope = scope;
            ExportedNodes = nodes.ToList();
        }
    }
}
