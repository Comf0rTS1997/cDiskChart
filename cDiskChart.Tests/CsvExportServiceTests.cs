using System.Text;
using cDiskChart.Models;
using cDiskChart.Scanning;
using cDiskChart.Services;

namespace cDiskChart.Tests;

public sealed class CsvExportServiceTests
{
    private const string ExpectedHeader = "path,name,type,size,files,percent of root,modified";
    private const long DocumentSize = 750;
    private const long ImageSize = 250;
    private const long DriveTotal = 2000;
    private const long DriveFree = 600;
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Theory]
    [InlineData("plain.txt", "plain.txt")]
    [InlineData("a,b.txt", "\"a,b.txt\"")]
    [InlineData("say \"hi\".txt", "\"say \"\"hi\"\".txt\"")]
    [InlineData("line\nbreak", "\"line\nbreak\"")]
    [InlineData("carriage\rreturn", "\"carriage\rreturn\"")]
    [InlineData("", "")]
    public void EscapeField_QuotesOnlyWhenNeededAndDoublesQuotes(string value, string expected)
    {
        Assert.Equal(expected, CsvExportService.EscapeField(value));
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-rf", "'-rf")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("=a,b", "\"'=a,b\"")]
    [InlineData("a=b", "a=b")]
    public void EscapeField_GuardsLeadingFormulaCharacters(string value, string expected)
    {
        Assert.Equal(expected, CsvExportService.EscapeField(value));
    }

    [Fact]
    public void Export_WritesSyntheticRowsWithEmptyPathAndModified()
    {
        var root = DriveSpaceInfo.AddDriveSynthetics(CreateTree(), DriveTotal, DriveFree);
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(root, csvPath);

        var lines = File.ReadAllLines(csvPath);
        Assert.Contains(",Free space,Free space,600,0,,", lines);
        Assert.Contains(",Hidden space,Hidden space,400,0,,", lines);
        Assert.Contains(@"X:\data,data,Folders,2000,2,100.00,2026-01-02 03:04:05", lines);
        Assert.Contains(@"X:\data\photos,photos,Folders,250,1,25.00,2026-01-02 03:04:05", lines);
    }

    [Fact]
    public void Export_LeavesModifiedEmptyWhenTheDateIsUnknown()
    {
        var root = FileNode.CreateRoot(@"X:\data", modified);
        root.AddChildUnordered(FileNode.CreateFile("report.docx", DocumentSize, DateTime.MinValue));
        root.AggregateSubtree();
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(root, csvPath);

        Assert.Contains(@"X:\data\report.docx,report.docx,Documents,750,1,100.00,", File.ReadAllLines(csvPath));
    }

    [Fact]
    public void Export_WritesHeaderAndOneRecordPerNodeInTreeOrder()
    {
        var root = CreateTree();
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(root, csvPath);

        var lines = File.ReadAllLines(csvPath);
        Assert.Equal(new[]
        {
            ExpectedHeader,
            @"X:\data,data,Folders,1000,2,100.00,2026-01-02 03:04:05",
            @"""X:\data\report, final """"v2"""".docx"",""report, final """"v2"""".docx"",Documents,750,1,75.00,2026-01-02 03:04:05",
            @"X:\data\photos,photos,Folders,250,1,25.00,2026-01-02 03:04:05",
            @"X:\data\photos\cat.jpg,cat.jpg,Images,250,1,25.00,2026-01-02 03:04:05",
        }, lines);
    }

    [Fact]
    public void Export_OfNodeListWritesOnlyThoseNodesInGivenOrder()
    {
        var root = CreateTree();
        var photos = Assert.Single(root.Children, child => child.Name == "photos");
        var cat = Assert.Single(photos.Children);
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(photos, new[] { cat, photos }, csvPath);

        Assert.Equal(new[]
        {
            ExpectedHeader,
            @"X:\data\photos\cat.jpg,cat.jpg,Images,250,1,100.00,2026-01-02 03:04:05",
            @"X:\data\photos,photos,Folders,250,1,100.00,2026-01-02 03:04:05",
        }, File.ReadAllLines(csvPath));
    }

    [Fact]
    public void Export_OfNodeListLeavesSyntheticRowsWithoutPercent()
    {
        var root = DriveSpaceInfo.AddDriveSynthetics(CreateTree(), DriveTotal, DriveFree);
        var photos = Assert.Single(root.Children, child => child.Name == "photos");
        var free = Assert.Single(root.Children, child => child.Category == FileCategory.FreeSpace);
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(photos, new[] { photos.Children[0], free, photos }, csvPath);

        Assert.Equal(new[]
        {
            ExpectedHeader,
            @"X:\data\photos\cat.jpg,cat.jpg,Images,250,1,100.00,2026-01-02 03:04:05",
            ",Free space,Free space,600,0,,",
            @"X:\data\photos,photos,Folders,250,1,100.00,2026-01-02 03:04:05",
        }, File.ReadAllLines(csvPath));
    }

    [Fact]
    public void Export_OfNodeListAcrossTheTreeExcludesFreeSpaceFromPercent()
    {
        var root = DriveSpaceInfo.AddDriveSynthetics(CreateTree(), DriveTotal, DriveFree);
        var cat = Assert.Single(Assert.Single(root.Children, child => child.Name == "photos").Children);
        var report = Assert.Single(root.Children, child => child.Category == FileCategory.Documents);
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(root, new[] { report, cat }, csvPath);

        var lines = File.ReadAllLines(csvPath);
        Assert.EndsWith(",750,1,75.00,2026-01-02 03:04:05", lines[1]);
        Assert.Equal(@"X:\data\photos\cat.jpg,cat.jpg,Images,250,1,25.00,2026-01-02 03:04:05", lines[2]);
    }

    [Theory]
    [InlineData(false, "25.00")]
    [InlineData(true, "100.00")]
    public void Export_WithScopeMeasuresRowsAgainstTheViewedFolder(bool viewPhotos, string expectedPercent)
    {
        var root = DriveSpaceInfo.AddDriveSynthetics(CreateTree(), DriveTotal, DriveFree);
        var photos = Assert.Single(root.Children, child => child.Name == "photos");
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(viewPhotos ? photos : root, new[] { photos.Children[0] }, csvPath);

        Assert.Equal(new[]
        {
            ExpectedHeader,
            $@"X:\data\photos\cat.jpg,cat.jpg,Images,250,1,{expectedPercent},2026-01-02 03:04:05",
        }, File.ReadAllLines(csvPath));
    }

    [Fact]
    public void Export_UsesUtf8WithByteOrderMarkAndCrLf()
    {
        var root = CreateTree();
        using var directory = new ScanTestDirectory();
        var csvPath = directory.GetPath("export.csv");

        new CsvExportService().Export(root, csvPath);

        var bytes = File.ReadAllBytes(csvPath);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes.Take(Encoding.UTF8.GetPreamble().Length));
        Assert.Contains(ExpectedHeader + "\r\n", Encoding.UTF8.GetString(bytes));
    }

    private static FileNode CreateTree()
    {
        var root = FileNode.CreateRoot(@"X:\data", modified);
        var photos = FileNode.CreateDirectory("photos", modified);
        root.AddChildUnordered(photos);
        root.AddChildUnordered(FileNode.CreateFile("report, final \"v2\".docx", DocumentSize, modified));
        photos.AddChildUnordered(FileNode.CreateFile("cat.jpg", ImageSize, modified));
        root.AggregateSubtree();
        return root;
    }
}
