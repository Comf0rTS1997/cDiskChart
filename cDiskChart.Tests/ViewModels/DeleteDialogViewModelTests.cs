using System.Globalization;
using cDiskChart.Services;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class DeleteDialogViewModelTests
{
    private const string RootPath = @"X:\Data";
    private const long ReportLength = 4000;
    private const long NotesLength = 1000;
    private const long ClipLength = 9000;
    private const int FilesPerSecond = 1;
    private const int ScannedFiles = 3;
    private const int TargetCount = 2;
    private const int OverReportedFiles = 5;
    private const long OverReportedBytes = 100_000;
    private const int WarmUpTicks = 10;
    private const string NoTimeLeft = "";
    private static readonly TimeSpan tick = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void Message_NamesOneItemOrCountsMany_WithTheTotalSize()
    {
        var root = ViewModelTestMain.CreateTree(RootPath);
        var docs = root.Children.Single(child => child.Name == "Docs");
        var media = root.Children.Single(child => child.Name == "Media");

        using var single = new DeleteDialogViewModel(new[] { docs }, new ViewModelTestClock());
        using var many = new DeleteDialogViewModel(new[] { docs, media }, new ViewModelTestClock());

        Assert.Contains("\"Docs\"", single.Message);
        Assert.Contains(SizeFormatter.Format(ReportLength + NotesLength), single.Message);
        Assert.Contains(string.Format(CultureInfo.CurrentCulture, "{0:N0} items", TargetCount), many.Message);
        Assert.Contains(SizeFormatter.Format(ReportLength + NotesLength + ClipLength), many.Message);
        Assert.Equal("Delete", single.DestructiveText);
        Assert.Equal("Cancel", single.CloseText);
        Assert.NotNull(single.DestructiveCommand);
    }

    [Fact]
    public async Task RequestClose_BeforeDeleting_DeclinesAndCloses()
    {
        using var dialog = CreateDialog(new ViewModelTestClock());

        var closes = dialog.RequestClose();

        Assert.True(closes);
        Assert.False(await dialog.Confirmation);
        Assert.False(dialog.Cancellation.IsCancellationRequested);
    }

    [Fact]
    public async Task Delete_SwitchesToProgressInTheSameDialog()
    {
        using var dialog = CreateDialog(new ViewModelTestClock());
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dialog.DestructiveCommand!.Execute(null);

        Assert.True(await dialog.Confirmation);
        Assert.True(dialog.IsDeleting);
        Assert.Null(dialog.DestructiveCommand);
        Assert.Contains(nameof(DeleteDialogViewModel.DestructiveCommand), changed);
        Assert.Contains(nameof(DeleteDialogViewModel.Title), changed);
        Assert.Equal(0, dialog.Fraction);
        Assert.StartsWith(string.Format(CultureInfo.CurrentCulture, "Deleting 0 of {0:N0} files", ScannedFiles), dialog.ProgressText);
    }

    [Fact]
    public void RequestClose_WhileDeleting_CancelsAndStaysOpen()
    {
        using var dialog = CreateDialog(new ViewModelTestClock());
        dialog.DestructiveCommand!.Execute(null);

        var closes = dialog.RequestClose();

        Assert.False(closes);
        Assert.True(dialog.Cancellation.IsCancellationRequested);
        Assert.NotEmpty(dialog.EtaText);
    }

    [Fact]
    public void Report_BeyondTheScanTotals_IsClampedToThem()
    {
        using var dialog = CreateDialog(new ViewModelTestClock());
        dialog.DestructiveCommand!.Execute(null);
        var total = SizeFormatter.Format(ReportLength + NotesLength + ClipLength);

        dialog.Report(new DeleteProgress(OverReportedFiles, OverReportedBytes));

        Assert.Equal(1, dialog.Fraction);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, "Deleting {0:N0} of {1:N0} files · {2} of {3}", ScannedFiles, ScannedFiles, total, total), dialog.ProgressText);
    }

    [Fact]
    public void Report_ShowsTimeLeftOnlyOnceTheRateIsStable()
    {
        var clock = new ViewModelTestClock();
        using var dialog = CreateDialog(clock);
        dialog.DestructiveCommand!.Execute(null);

        clock.Advance(TimeSpan.FromSeconds(1));
        dialog.Report(new DeleteProgress(FilesPerSecond, ReportLength));
        var early = dialog.EtaText;
        for (var step = 0; step < WarmUpTicks; step++)
        {
            clock.Advance(tick);
            dialog.Report(new DeleteProgress(FilesPerSecond, ReportLength));
        }

        clock.Advance(tick);
        dialog.Report(new DeleteProgress(2 * FilesPerSecond, ReportLength + NotesLength));

        Assert.Equal(NoTimeLeft, early);
        Assert.Equal(ScanningFormat.UnderAMinuteText, dialog.EtaText);
    }

    private static DeleteDialogViewModel CreateDialog(TimeProvider clock)
    {
        var root = ViewModelTestMain.CreateTree(RootPath);
        return new DeleteDialogViewModel(root.Children.ToList(), clock);
    }
}
