using cDiskChart.Services;

namespace cDiskChart.Tests;

public sealed class FileActionServiceTests
{
    private const int SmallLength = 100;
    private const int LargeLength = 5000;
    private const int ManyFileCount = 10;
    private const int LongPathSegmentLength = 60;
    private const int LongPathSegmentCount = 5;
    private const int ShellPathLimit = 260;
    private const string TargetName = "Target";
    private const string OutsideName = "Outside";
    private const string KeptFileName = "keep.txt";

    [Fact]
    public async Task DeletePermanently_RemovesFilesAndNestedFolders()
    {
        using var directory = new ScanTestDirectory();
        directory.CreateFile(Path.Combine(TargetName, "a.txt"), SmallLength);
        directory.CreateFile(Path.Combine(TargetName, "Sub", "b.txt"), LargeLength);
        directory.CreateFile(Path.Combine(TargetName, "Sub", "Deeper", "c.txt"), SmallLength);
        directory.CreateDirectory(Path.Combine(TargetName, "Empty"));
        var target = directory.GetPath(TargetName);

        var result = await DeleteAsync(target);

        Assert.False(Directory.Exists(target));
        Assert.Equal(new DeleteProgress(3, SmallLength + LargeLength + SmallLength), result.Deleted);
        Assert.Empty(result.Failures);
        Assert.Empty(result.Survivors);
        Assert.Empty(result.PartlyDeleted);
        Assert.False(result.IsCanceled);
    }

    [Fact]
    public async Task DeletePermanently_ClearsReadOnlyOnFilesAndFolders()
    {
        using var directory = new ScanTestDirectory();
        var file = directory.CreateFile(Path.Combine(TargetName, "ReadOnly", "locked-down.txt"), SmallLength);
        var folder = directory.GetPath(Path.Combine(TargetName, "ReadOnly"));
        var loose = directory.CreateFile("loose.txt", SmallLength);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        File.SetAttributes(folder, FileAttributes.Directory | FileAttributes.ReadOnly);
        File.SetAttributes(loose, FileAttributes.ReadOnly);

        var result = await DeleteAsync(directory.GetPath(TargetName), loose);

        Assert.False(Directory.Exists(directory.GetPath(TargetName)));
        Assert.False(File.Exists(loose));
        Assert.Empty(result.Failures);
    }

    [ScanJunctionFact]
    public async Task DeletePermanently_JunctionInsideATarget_IsRemovedButItsTargetSurvives()
    {
        using var directory = new ScanTestDirectory();
        var kept = directory.CreateFile(Path.Combine(OutsideName, KeptFileName), SmallLength);
        directory.CreateFile(Path.Combine(TargetName, "a.txt"), SmallLength);
        Assert.True(ScanLinkSupport.TryCreateJunction(directory.GetPath(Path.Combine(TargetName, "link")), directory.GetPath(OutsideName)));

        var result = await DeleteAsync(directory.GetPath(TargetName));

        Assert.False(Directory.Exists(directory.GetPath(TargetName)));
        Assert.True(File.Exists(kept));
        Assert.Empty(result.Failures);
        Assert.Equal(1, result.Deleted.Files);
    }

    [ScanJunctionFact]
    public async Task DeletePermanently_TargetThatIsAJunction_IsUnlinkedOnly()
    {
        using var directory = new ScanTestDirectory();
        var kept = directory.CreateFile(Path.Combine(OutsideName, KeptFileName), SmallLength);
        var link = directory.GetPath("link");
        Assert.True(ScanLinkSupport.TryCreateJunction(link, directory.GetPath(OutsideName)));
        File.SetAttributes(link, File.GetAttributes(link) | FileAttributes.ReadOnly);

        var result = await DeleteAsync(link);

        Assert.False(Directory.Exists(link));
        Assert.True(File.Exists(kept));
        Assert.Empty(result.Failures);
        Assert.Equal(0, result.Deleted.Files);
    }

    [ScanSymbolicLinkFact]
    public async Task DeletePermanently_SymbolicLinks_AreUnlinkedOnly()
    {
        using var directory = new ScanTestDirectory();
        var kept = directory.CreateFile(Path.Combine(OutsideName, KeptFileName), SmallLength);
        var targetLink = directory.GetPath("link");
        directory.CreateDirectory(TargetName);
        Assert.True(ScanLinkSupport.TryCreateDirectorySymbolicLink(targetLink, directory.GetPath(OutsideName)));
        Assert.True(ScanLinkSupport.TryCreateDirectorySymbolicLink(directory.GetPath(Path.Combine(TargetName, "inner-link")), directory.GetPath(OutsideName)));

        var result = await DeleteAsync(targetLink, directory.GetPath(TargetName));

        Assert.False(Directory.Exists(targetLink));
        Assert.False(Directory.Exists(directory.GetPath(TargetName)));
        Assert.True(File.Exists(kept));
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task DeletePermanently_LockedFile_IsReportedWhileTheRestIsDeleted()
    {
        using var directory = new ScanTestDirectory();
        var deleted = directory.CreateFile(Path.Combine(TargetName, "a.txt"), SmallLength);
        var locked = directory.CreateFile(Path.Combine(TargetName, "locked.bin"), LargeLength);
        directory.CreateFile(Path.Combine(TargetName, "Sub", "c.txt"), SmallLength);
        var target = directory.GetPath(TargetName);

        DeleteResult result;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = await DeleteAsync(target);
        }

        Assert.Equal(locked, Assert.Single(result.Failures).Path);
        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(deleted));
        Assert.False(Directory.Exists(directory.GetPath(Path.Combine(TargetName, "Sub"))));
        Assert.Equal(new[] { target, locked }.Order(), result.Survivors.Order());
        Assert.Equal(new[] { target }, result.PartlyDeleted);
        Assert.Equal(new DeleteProgress(2, SmallLength + SmallLength), result.Deleted);
    }

    [Fact]
    public async Task DeletePermanently_Cancel_StopsEarlyAndReportsWhatWasDeleted()
    {
        using var directory = new ScanTestDirectory();
        for (var index = 0; index < ManyFileCount; index++)
        {
            directory.CreateFile(Path.Combine(TargetName, $"file{index}.bin"), SmallLength);
        }

        var target = directory.GetPath(TargetName);
        var other = directory.CreateFile("other.bin", SmallLength);
        using var cancellation = new CancellationTokenSource();
        var progress = new RecordingProgress(cancellation);

        var result = await CreateService().DeletePermanentlyAsync(new[] { target, other }, progress, cancellation.Token);

        var left = Directory.EnumerateFiles(target).ToList();
        Assert.True(result.IsCanceled);
        Assert.Equal(new DeleteProgress(1, SmallLength), result.Deleted);
        Assert.Equal(ManyFileCount - 1, left.Count);
        Assert.True(File.Exists(other));
        Assert.Equal(left.Append(target).Append(other).Order(), result.Survivors.Order());
        Assert.Equal(new[] { target }, result.PartlyDeleted);
    }

    [Fact]
    public async Task DeletePermanently_ProgressRisesMonotonicallyAndEndsAtTheTotals()
    {
        using var directory = new ScanTestDirectory();
        long totalBytes = 0;
        for (var index = 0; index < ManyFileCount; index++)
        {
            directory.CreateFile(Path.Combine(TargetName, $"Sub{index % 3}", $"file{index}.bin"), SmallLength + index);
            totalBytes += SmallLength + index;
        }

        var progress = new RecordingProgress();

        await CreateService().DeletePermanentlyAsync(new[] { directory.GetPath(TargetName) }, progress, CancellationToken.None);

        Assert.NotEmpty(progress.Reports);
        Assert.All(progress.Reports.Zip(progress.Reports.Skip(1)), pair => Assert.True(pair.Second.Files >= pair.First.Files && pair.Second.Bytes >= pair.First.Bytes));
        Assert.Equal(new DeleteProgress(ManyFileCount, totalBytes), progress.Reports[^1]);
    }

    [Fact]
    public async Task DeletePermanently_HandlesPathsBeyondTheShellLimit()
    {
        using var directory = new ScanTestDirectory();
        var deep = TargetName;
        for (var index = 0; index < LongPathSegmentCount; index++)
        {
            deep = Path.Combine(deep, new string((char)('a' + index), LongPathSegmentLength));
        }

        var file = directory.CreateFile(Path.Combine(deep, "deep.bin"), SmallLength);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Assert.True(file.Length > ShellPathLimit);

        var result = await DeleteAsync(directory.GetPath(TargetName));

        Assert.False(Directory.Exists(directory.GetPath(TargetName)));
        Assert.Empty(result.Failures);
        Assert.Equal(1, result.Deleted.Files);
    }

    [Fact]
    public async Task DeletePermanently_MissingTarget_CountsAsGone()
    {
        using var directory = new ScanTestDirectory();

        var result = await DeleteAsync(directory.GetPath("missing.bin"));

        Assert.Empty(result.Failures);
        Assert.Empty(result.Survivors);
    }

    [Fact]
    public async Task DeletePermanently_RejectsRelativePathsAndVolumeRoots()
    {
        var service = CreateService();
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;

        await Assert.ThrowsAsync<ArgumentException>(() => service.DeletePermanentlyAsync(new[] { "relative.bin" }, new RecordingProgress(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeletePermanentlyAsync(new[] { root }, new RecordingProgress(), CancellationToken.None));
    }

    private static FileActionService CreateService()
    {
        return new FileActionService(TimeProvider.System);
    }

    private static Task<DeleteResult> DeleteAsync(params string[] paths)
    {
        return CreateService().DeletePermanentlyAsync(paths, new RecordingProgress(), CancellationToken.None);
    }

    /// <summary>Synchronous, so every report is kept in order; with a source, the first report cancels the run.</summary>
    private sealed class RecordingProgress : IProgress<DeleteProgress>
    {
        private readonly CancellationTokenSource? cancelOnFirstReport;

        public RecordingProgress()
        {
        }

        public RecordingProgress(CancellationTokenSource cancelOnFirstReport)
        {
            this.cancelOnFirstReport = cancelOnFirstReport;
        }

        public List<DeleteProgress> Reports { get; } = new();

        public void Report(DeleteProgress value)
        {
            Reports.Add(value);
            cancelOnFirstReport?.Cancel();
        }
    }
}
