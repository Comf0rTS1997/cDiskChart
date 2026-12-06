using System.Globalization;
using cDiskChart.Models;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsViewModelGrowthTests
{
    private const string RootPath = @"C:\grown";
    private const string DocsName = "Docs";
    private const string ReportPath = @"Docs\report.pdf";
    private const string ExportPath = @"C:\export\growth.csv";
    private const string UsageFileCountFormat = "{0:N0} file(s)";
    private const string UnexpectedExport = "Only the folder export is expected here.";
    private const long ReportSize = 4000;
    private const long NotesSize = 1000;
    private const long ClipSize = 9000;
    private const long DocsSize = ReportSize + NotesSize;
    private const long TotalSize = DocsSize + ClipSize;
    private const int DocsFileCount = 2;
    private const int TotalFileCount = 3;

    private static readonly DateTimeOffset previousScan = new(2026, 11, 2, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Growth_ExposesTheGrowthInfoItWasGiven()
    {
        var growth = new ResultsGrowthInfo(previousScan);

        var results = CreateGrowth(CreateTree(), growth);

        Assert.Same(growth, results.Growth);
        Assert.True(results.IsGrowth);
        Assert.False(results.Actions.AllowsRemoval);
    }

    [Fact]
    public void Growth_RowsReadAsAdditionsAndFoldersCountNewOrGrownFiles()
    {
        var root = CreateTree();

        var results = CreateGrowth(root);

        var docs = Assert.Single(results.Items, row => row.Name == DocsName);
        Assert.Equal(Format(ResultsText.GrowthSizeFormat, SizeFormatter.Format(DocsSize)), docs.SizeText);
        Assert.Equal(Format(ResultsText.GrowthFileCountFormat, DocsFileCount), docs.DetailText);
        Assert.Equal((double)DocsSize / TotalSize, docs.Fraction);
    }

    [Fact]
    public void Growth_StatusTextNamesTheGrowthAndThePreviousScan()
    {
        var root = CreateTree();

        var results = CreateGrowth(root);

        var expected = Format(ResultsText.GrowthStatusFormat, root.FullPath, SizeFormatter.Format(TotalSize), TotalFileCount, previousScan.ToLocalTime());
        Assert.Equal(expected, results.StatusText);
        Assert.Contains(previousScan.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), results.StatusText);
    }

    [Fact]
    public void Growth_InfoTextAndListSubtitleReadAsAdditions()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);
        var docs = SunburstTestTree.Find(root, DocsName);

        results.HoveredNode = docs;

        var share = (double)DocsSize / TotalSize;
        Assert.Equal(Format(ResultsText.GrowthInfoFormat, docs.FullPath, SizeFormatter.Format(DocsSize), DocsFileCount, share), results.InfoText);
        Assert.Equal(Format(ResultsText.GrowthChildrenSubtitleFormat, SizeFormatter.Format(TotalSize), root.Children.Count), results.ListSubtitle);
    }

    [Fact]
    public void Growth_DeleteAndCollectorCommandsCannotExecute()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);
        var report = SunburstTestTree.Find(root, ReportPath);
        results.NavigateToCommand.Execute(report.Parent);
        results.SelectedNode = report;

        results.AddSelectedToCollectorCommand.Execute(null);
        results.Actions.AddToCollectorCommand.Execute(report);

        Assert.False(results.DeleteSelectedCommand.CanExecute(null));
        Assert.False(results.AddSelectedToCollectorCommand.CanExecute(null));
        Assert.False(results.Actions.DeleteCommand.CanExecute(report));
        Assert.False(results.Actions.AddToCollectorCommand.CanExecute(report));
        Assert.False(results.Collector.HasItems);
    }

    [Fact]
    public void Usage_DeleteAndCollectorCommandsCanExecute()
    {
        var root = CreateTree();
        var results = CreateUsage(root);
        var report = SunburstTestTree.Find(root, ReportPath);
        results.NavigateToCommand.Execute(report.Parent);
        results.SelectedNode = report;

        Assert.True(results.Actions.AllowsRemoval);
        Assert.True(results.DeleteSelectedCommand.CanExecute(null));
        Assert.True(results.AddSelectedToCollectorCommand.CanExecute(null));
        Assert.True(results.Actions.DeleteCommand.CanExecute(report));
        Assert.True(results.Actions.AddToCollectorCommand.CanExecute(report));

        results.AddSelectedToCollectorCommand.Execute(null);

        Assert.Equal(new[] { report }, results.Collector.Nodes);
    }

    [Fact]
    public void Growth_KeepsShellActionsAndScanFolder()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);
        var docs = SunburstTestTree.Find(root, DocsName);

        Assert.True(results.Actions.RevealCommand.CanExecute(docs));
        Assert.True(results.Actions.OpenCommand.CanExecute(docs));
        Assert.True(results.Actions.CopyPathCommand.CanExecute(docs));
        Assert.True(results.Actions.PropertiesCommand.CanExecute(docs));
        Assert.True(results.Actions.ScanFolderCommand.CanExecute(docs));
    }

    [Fact]
    public void Growth_WithNothingGrown_ShowsTheEmptyMessage()
    {
        var results = CreateGrowth(SunburstTestTree.Root(RootPath));

        Assert.True(results.IsGrowthEmpty);
        Assert.Equal(Format(ResultsText.GrowthEmptyFormat, previousScan.ToLocalTime()), results.GrowthEmptyText);
    }

    [Fact]
    public void Growth_WithData_IsNotEmpty()
    {
        var results = CreateGrowth(CreateTree());

        Assert.False(results.IsGrowthEmpty);
    }

    [Fact]
    public void Usage_WithEmptyRoot_NeverShowsTheGrowthMessage()
    {
        var results = CreateUsage(SunburstTestTree.Root(RootPath));

        Assert.Null(results.Growth);
        Assert.False(results.IsGrowth);
        Assert.False(results.IsGrowthEmpty);
        Assert.Equal(string.Empty, results.GrowthEmptyText);
    }

    [Fact]
    public void Growth_SuggestedExportFileName_GainsAGrowthSuffix()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);

        var folderName = results.SuggestedExportFileName;
        results.ToggleCategoryCommand.Execute(results.Legend.First());
        var matchesName = results.SuggestedExportFileName;

        Assert.Equal(Format(ResultsText.ExportFolderGrowthFileFormat, root.Name), folderName);
        Assert.Equal(Format(ResultsText.ExportMatchesGrowthFileFormat, root.Name), matchesName);
    }

    [Fact]
    public void Usage_SuggestedExportFileName_IsUnchanged()
    {
        var root = CreateTree();
        var results = CreateUsage(root);

        var folderName = results.SuggestedExportFileName;
        results.ToggleCategoryCommand.Execute(results.Legend.First());
        var matchesName = results.SuggestedExportFileName;

        Assert.Equal(Format(ResultsText.ExportFolderFileFormat, root.Name), folderName);
        Assert.Equal(Format(ResultsText.ExportMatchesFileFormat, root.Name), matchesName);
    }

    [Fact]
    public async Task Growth_ExportWritesTheGrowthTree()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);
        var exporter = new RecordingFolderExporter();

        var written = await results.ExportAsync(exporter, ExportPath);

        Assert.NotNull(written);
        Assert.Same(root, exporter.ExportedRoot);
    }

    [Fact]
    public void Usage_TextsAreUnchanged()
    {
        var root = CreateTree();
        var results = CreateUsage(root);
        var docs = SunburstTestTree.Find(root, DocsName);

        results.HoveredNode = docs;

        var row = Assert.Single(results.Items, item => item.Node == docs);
        Assert.Equal(SizeFormatter.Format(DocsSize), row.SizeText);
        Assert.Equal(Format(UsageFileCountFormat, DocsFileCount), row.DetailText);
        Assert.Equal(Format(ResultsText.StatusFormat, root.FullPath, SizeFormatter.Format(TotalSize), TotalFileCount, TimeSpan.Zero.TotalSeconds), results.StatusText);
        Assert.Equal(Format(ResultsText.InfoFormat, docs.FullPath, SizeFormatter.Format(DocsSize), DocsFileCount, (double)DocsSize / TotalSize), results.InfoText);
        Assert.Equal(Format(ResultsText.ChildrenSubtitleFormat, SizeFormatter.Format(TotalSize), root.Children.Count), results.ListSubtitle);
    }

    [Fact]
    public void Growth_LegendExportAndChartSizesReadAsAdditions()
    {
        var root = CreateTree();

        var results = CreateGrowth(root);

        var media = Assert.Single(results.Legend, chip => chip.Total == ClipSize);
        Assert.Equal(Format(ResultsText.GrowthSizeFormat, SizeFormatter.Format(ClipSize)), media.TotalText);
        Assert.Equal(Format(ResultsText.ExportFolderGrowthDescriptionFormat, root.Name, SizeFormatter.Format(TotalSize)), results.ExportDescription);
        Assert.Equal(ResultsText.GrowthSizePrefix, results.ChartSizePrefix);
    }

    [Fact]
    public void Growth_FilteredExportDescriptionNamesTheGrowth()
    {
        var root = CreateTree();
        var results = CreateGrowth(root);

        var chip = results.Legend.First();

        results.ToggleCategoryCommand.Execute(chip);

        var filter = Format(ResultsText.FilteredCategorySubtitleFormat, FileCategoryInfo.GetDisplayName(chip.Category));
        Assert.Equal(Format(ResultsText.ExportMatchesGrowthDescriptionFormat, root.Name, filter), results.ExportDescription);
    }

    [Fact]
    public void Usage_LegendExportAndChartSizesAreUnchanged()
    {
        var root = CreateTree();

        var results = CreateUsage(root);

        var media = Assert.Single(results.Legend, chip => chip.Total == ClipSize);
        Assert.Equal(SizeFormatter.Format(ClipSize), media.TotalText);
        Assert.Equal(Format(ResultsText.ExportFolderDescriptionFormat, root.Name), results.ExportDescription);
        Assert.Equal(string.Empty, results.ChartSizePrefix);
    }

    private static FileNode CreateTree()
    {
        return SunburstTestTree.Root(
            RootPath,
            SunburstTestTree.Dir(DocsName, SunburstTestTree.File("report.pdf", ReportSize), SunburstTestTree.File("notes.txt", NotesSize)),
            SunburstTestTree.Dir("Media", SunburstTestTree.File("clip.mp4", ClipSize)));
    }

    private static ResultsViewModel CreateGrowth(FileNode root)
    {
        return CreateGrowth(root, new ResultsGrowthInfo(previousScan));
    }

    private static ResultsViewModel CreateGrowth(FileNode root, ResultsGrowthInfo growth)
    {
        var dialogs = new ViewModelTestDialogs();
        var fileActions = ViewModelTestFileActions.DeletingForReal();
        var deleter = ViewModelTestTree.CreateDeleter(root, fileActions, dialogs);
        var services = ViewModelTestTree.CreateServices(fileActions, dialogs, new ViewModelTestDialogHost());
        return new ResultsViewModel(root, ResultsTreeSummary.Compute(root), TimeSpan.Zero, deleter, services, growth);
    }

    private static ResultsViewModel CreateUsage(FileNode root)
    {
        return ViewModelTestTree.CreateResults(root, ViewModelTestFileActions.DeletingForReal(), new ViewModelTestDialogs()).Results;
    }

    private static string Format(string format, params object[] arguments)
    {
        return string.Format(CultureInfo.CurrentCulture, format, arguments);
    }

    private sealed class RecordingFolderExporter : ICsvExportService
    {
        public FileNode? ExportedRoot { get; private set; }

        public void Export(FileNode root, string filePath)
        {
            ExportedRoot = root;
        }

        public void Export(IEnumerable<FileNode> nodes, string filePath)
        {
            throw new InvalidOperationException(UnexpectedExport);
        }

        public void Export(FileNode scope, IEnumerable<FileNode> nodes, string filePath)
        {
            throw new InvalidOperationException(UnexpectedExport);
        }
    }
}
