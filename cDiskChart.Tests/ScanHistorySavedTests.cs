using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using cDiskChart.History;
using cDiskChart.Models;
using cDiskChart.Scanning;
using Tree = cDiskChart.Tests.SunburstTestTree;

namespace cDiskChart.Tests;

public sealed class ScanHistorySavedTests
{
    private const string RootPath = @"X:\data";
    private const string OtherRootPath = @"X:\other";
    private const int VersionOne = 1;
    private const int DeepLevels = 10_000;
    private const long LeafSize = 10;
    private const int WideFolders = 20;
    private const int WideFilesPerFolder = 50;
    private const int ConcurrentCalls = 8;
    private const int ConcurrentRounds = 10;
    private const long DriveTotal = 100_000;
    private const long DriveFree = 40_000;
    private const long HardLinkSize = 40;

    // The file sizes of CreateDriveTree, where the hard-link duplicate and the cloud-only file count zero.
    private const long DriveTreeScannedBytes = 6_370;
    private const long DriveTreeFileCount = 9;

    private static readonly DateTimeOffset firstScan = new(2026, 3, 1, 8, 0, 0, TimeSpan.FromHours(2));
    private static readonly DateTimeOffset secondScan = new(2026, 3, 2, 9, 30, 0, TimeSpan.FromHours(-5));

    // Well inside the save's retry window, yet long enough that the first replace attempts hit it.
    private static readonly TimeSpan briefForeignHold = TimeSpan.FromMilliseconds(50);

    public enum Damage
    {
        TruncatedBody,
        FlippedBodyByte,
        FlippedChecksum,
        UnknownVersion,
    }

    [Fact]
    public void Load_RoundTripsNamesStructureSizesAndCountsWithoutFreeOrHiddenSpace()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var scanned = CreateDriveTree();
        store.CompareAndSave(scanned, firstScan, CancellationToken.None);

        var saved = store.Load(RootPath, CancellationToken.None);

        Assert.Equal(DriveTotal, scanned.Size);
        Assert.NotNull(saved);
        Assert.Equal(firstScan, saved.ScannedAt);
        Assert.Equal(RootPath, saved.Root.FullPath);
        Assert.Equal("data", saved.Root.Name);
        Assert.Null(saved.Root.Parent);
        Assert.Equal(DriveTreeScannedBytes, saved.Root.Size);
        Assert.Equal(DriveTreeFileCount, saved.Root.FileCount);
        Assert.Equal(new[] { "media", "top.bin", "docs" }, saved.Root.Children.Take(3).Select(child => child.Name));
        AssertSameTree(scanned, saved.Root);
        Assert.All(Tree.SelfAndDescendants(saved.Root), AssertHasNoScanOnlyFacts);
        Assert.NotNull(store.Load(@"x:\DATA\", CancellationToken.None));
    }

    [Fact]
    public void ListSaved_ScannedBytesMatchTheFileSizesTheLoadedTreeSums()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(CreateDriveTree(), firstScan, CancellationToken.None);

        var listed = Assert.Single(store.ListSaved());
        var saved = store.Load(listed.RootPath, CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal(saved.Root.Size, listed.ScannedBytes);
    }

    [Fact]
    public void ListSaved_ReturnsRootPathScanTimeAndScannedBytesPerRoot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(CreateDriveTree(), firstScan, CancellationToken.None);
        store.CompareAndSave(Tree.Root(OtherRootPath + @"\", Tree.File("a.bin", 15)), secondScan, CancellationToken.None);

        var listed = store.ListSaved().OrderBy(scan => scan.RootPath, StringComparer.Ordinal);

        var expected = new[]
        {
            new ScanHistorySavedScan(RootPath, firstScan, DriveTreeScannedBytes),
            new ScanHistorySavedScan(OtherRootPath, secondScan, 15),
        };
        Assert.Equal(expected, listed);
    }

    [Fact]
    public void BeforeAnySave_ListSavedIsEmptyAndLoadFindsNothing()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);

        Assert.Empty(store.ListSaved());
        Assert.Null(store.Load(RootPath, CancellationToken.None));
        Assert.False(Directory.Exists(ScanHistoryTestTree.GetStorePath(directory)));
    }

    [Fact]
    public void VersionOneSnapshot_IsListedWithoutBytesLoadsAndStaysAGrowthBaseline()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        Directory.CreateDirectory(ScanHistoryTestTree.GetStorePath(directory));
        WriteVersionOneSnapshot(GetSnapshotPath(directory, RootPath));

        var listed = Assert.Single(store.ListSaved());
        var saved = store.Load(RootPath, CancellationToken.None);
        var diff = store.CompareAndSave(
            Tree.Root(RootPath, Tree.File("b.bin", 80), Tree.Dir("docs", Tree.File("a.txt", 100), Tree.File("new.txt", 5))),
            secondScan,
            CancellationToken.None);
        var relisted = Assert.Single(store.ListSaved());

        Assert.Equal(new ScanHistorySavedScan(RootPath, firstScan, null), listed);
        Assert.NotNull(saved);
        Assert.Equal(firstScan, saved.ScannedAt);
        Assert.Equal(150, saved.Root.Size);
        Assert.Equal(2, saved.Root.FileCount);
        Assert.Equal(100, Tree.Find(saved.Root, @"docs\a.txt").Size);
        Assert.NotNull(diff);
        Assert.Equal(firstScan, diff.PreviousScannedAt);
        Assert.Equal(35, diff.Root.Size);
        Assert.Equal(new ScanHistorySavedScan(RootPath, secondScan, 185), relisted);
    }

    [Fact]
    public void ListSaved_SkipsDamagedForeignAndTemporaryFilesWithoutReadingBodies()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var good = Save(store, directory, RootPath);
        Rewrite(Save(store, directory, @"X:\truncated"), bytes => bytes[..(ScanHistoryFormat.Magic.Length + sizeof(int))]);
        Rewrite(Save(store, directory, @"X:\future"), bytes => WithVersion(bytes, ScanHistoryFormat.Version + 1));
        Rewrite(Save(store, directory, @"X:\ancient"), bytes => WithVersion(bytes, ScanHistoryFormat.OldestReadableVersion - 1));
        Rewrite(Save(store, directory, @"X:\garbage"), bytes => Enumerable.Range(0, bytes.Length).Select(index => (byte)(index * 31)).ToArray());
        Rewrite(Save(store, directory, @"X:\body"), bytes => Apply(Damage.FlippedChecksum, bytes));
        File.WriteAllBytes(GetStoreFilePath(directory, "empty" + ScanHistorySnapshot.Extension), Array.Empty<byte>());
        File.Copy(good, GetSnapshotPath(directory, @"X:\moved"));
        File.Copy(good, GetStoreFilePath(directory, "foreign" + ScanHistorySnapshot.Extension));
        File.Copy(good, good + ".copy" + ScanHistorySnapshot.TemporaryExtension);

        var listed = store.ListSaved().Select(scan => scan.RootPath).Order(StringComparer.Ordinal);

        // The damaged body still lists, because listing reads headers only and leaves body checks to Load.
        Assert.Equal(new[] { @"X:\body", RootPath }, listed);
    }

    [Fact]
    public void Load_ReturnsNullForAMissingRootOrASnapshotOfAnotherRoot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var other = Save(store, directory, OtherRootPath);

        var missing = store.Load(RootPath, CancellationToken.None);
        File.Copy(other, GetSnapshotPath(directory, RootPath));
        var foreign = store.Load(RootPath, CancellationToken.None);

        Assert.Null(missing);
        Assert.Null(foreign);
        Assert.NotNull(store.Load(OtherRootPath, CancellationToken.None));
    }

    [Theory]
    [InlineData(Damage.TruncatedBody)]
    [InlineData(Damage.FlippedBodyByte)]
    [InlineData(Damage.FlippedChecksum)]
    [InlineData(Damage.UnknownVersion)]
    public void Load_ThrowsADamagedSnapshotException(Damage damage)
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(CreateWideTree(1), firstScan, CancellationToken.None);
        Rewrite(GetSnapshotPath(directory, RootPath), bytes => Apply(damage, bytes));

        var exception = Record.Exception(() => store.Load(RootPath, CancellationToken.None));

        Assert.NotNull(exception);
        Assert.True(ScanHistoryFormat.IsDamagedSnapshot(exception), exception.ToString());
    }

    [Fact]
    public void Load_RebuildsTenThousandLevelsWithoutOverflow()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(ScanHistoryTestTree.Deep(RootPath, DeepLevels, Tree.File("leaf.bin", LeafSize)), firstScan, CancellationToken.None);

        var saved = store.Load(RootPath, CancellationToken.None);

        Assert.NotNull(saved);
        var node = saved.Root;
        for (var level = 0; level < DeepLevels; level++)
        {
            node = ScanHistoryTestTree.SingleChild(node);
            Assert.Equal("d" + level, node.Name);
            Assert.Equal(LeafSize, node.Size);
        }

        var leaf = ScanHistoryTestTree.SingleChild(node);
        Assert.Equal("leaf.bin", leaf.Name);
        Assert.Equal(LeafSize, leaf.Size);
    }

    [Fact]
    public void Load_CancelledThrowsAndLeavesTheSnapshotUsable()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(CreateDriveTree(), firstScan, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => store.Load(RootPath, cancellation.Token));
        Assert.NotNull(store.Load(RootPath, CancellationToken.None));
    }

    [Fact]
    public void SnapshotCopy_FreesTheFileForTheNextSaveAndStillLoadsTheOldTree()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var snapshot = new ScanHistorySnapshot(ScanHistoryTestTree.GetStorePath(directory), RootPath);
        Save(store, directory, RootPath);
        using var copy = snapshot.Copy();
        Assert.NotNull(copy);

        store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 30)), secondScan, CancellationToken.None);
        var old = snapshot.Load(copy, CancellationToken.None);
        var current = store.Load(RootPath, CancellationToken.None);

        Assert.NotNull(old);
        Assert.Equal(firstScan, old.ScannedAt);
        Assert.Equal(LeafSize, old.Root.Size);
        Assert.NotNull(current);
        Assert.Equal(secondScan, current.ScannedAt);
        Assert.Equal(30, current.Root.Size);
    }

    [Fact]
    public async Task ListSavedAndLoad_RunAlongsideSavesAndClearsWithoutFailing()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var calls = Enumerable.Range(1, ConcurrentCalls).Select(generation => Task.Run(() =>
        {
            for (var round = 0; round < ConcurrentRounds; round++)
            {
                store.CompareAndSave(CreateWideTree(generation), firstScan, CancellationToken.None);
                store.ListSaved();
                store.Load(RootPath, CancellationToken.None);
                store.Clear();
            }
        }));

        await Task.WhenAll(calls);
        store.CompareAndSave(CreateWideTree(1), secondScan, CancellationToken.None);
        var saved = store.Load(RootPath, CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal(saved.Root.Size, Assert.Single(store.ListSaved()).ScannedBytes);
    }

    [Fact]
    public void CompareAndSave_RidesOutABriefForeignHoldOnTheSnapshot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var foreignHold = OpenForeignHold(Save(store, directory, RootPath));

        // A dedicated thread, so a busy thread pool cannot stretch the hold past the retries.
        var release = new Thread(() =>
        {
            Thread.Sleep(briefForeignHold);
            foreignHold.Dispose();
        });
        release.Start();
        var diff = store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 30)), secondScan, CancellationToken.None);
        release.Join();

        Assert.NotNull(diff);
        Assert.Equal(firstScan, diff.PreviousScannedAt);
        Assert.Equal(secondScan, store.Load(RootPath, CancellationToken.None)?.ScannedAt);
    }

    [Fact]
    public void CompareAndSave_StillFailsAndKeepsTheOldSnapshotWhileTheHoldLasts()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        using (OpenForeignHold(Save(store, directory, RootPath)))
        {
            Assert.Throws<UnauthorizedAccessException>(
                () => store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 30)), secondScan, CancellationToken.None));
        }

        Assert.Empty(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.TemporaryExtension));
        Assert.Equal(firstScan, store.Load(RootPath, CancellationToken.None)?.ScannedAt);
    }

    [Fact]
    public void Forget_GoesThroughAForeignHoldThatSharesDelete()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var snapshot = Save(store, directory, RootPath);

        using (OpenForeignHold(snapshot))
        {
            store.Forget(RootPath);
        }

        Assert.False(File.Exists(snapshot));
        Assert.Empty(store.ListSaved());
    }

    // Holds every kind of node a scan makes, plus the free and hidden space of a drive root.
    private static FileNode CreateDriveTree()
    {
        var duplicate = Tree.File("copy.dll", HardLinkSize);
        duplicate.SetHardLinkRole(false, HardLinkSize);
        var root = Tree.Root(
            RootPath,
            Tree.Dir("docs", Tree.File("report.docx", 300), Tree.File("a.txt", 10), Tree.File("A.txt", 20), Tree.Dir("empty")),
            Tree.Dir("media", Tree.Dir("deep", Tree.File("clip.mp4", 5_000))),
            Tree.File("zero.bin", 0),
            Tree.CloudFile("cloud.docx"),
            Tree.File("lib.dll", HardLinkSize),
            duplicate,
            Tree.File("top.bin", 1_000));
        return DriveSpaceInfo.AddDriveSynthetics(root, DriveTotal, DriveFree);
    }

    private static FileNode CreateWideTree(int generation)
    {
        return ScanHistoryTestTree.Wide(RootPath, WideFolders, WideFilesPerFolder, (folder, file) => folder + file + generation);
    }

    private static string Save(ScanHistoryStore store, ScanTestDirectory directory, string rootPath)
    {
        store.CompareAndSave(Tree.Root(rootPath, Tree.File("a.bin", LeafSize)), firstScan, CancellationToken.None);
        return GetSnapshotPath(directory, rootPath);
    }

    // Shares read and delete like an antivirus or indexer scan, which still blocks a replace.
    private static FileStream OpenForeignHold(string path)
    {
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
    }

    private static string GetSnapshotPath(ScanTestDirectory directory, string rootPath)
    {
        return GetStoreFilePath(directory, ScanHistorySnapshot.GetFileName(rootPath));
    }

    private static string GetStoreFilePath(ScanTestDirectory directory, string fileName)
    {
        return Path.Combine(ScanHistoryTestTree.GetStorePath(directory), fileName);
    }

    private static void Rewrite(string path, Func<byte[], byte[]> change)
    {
        File.WriteAllBytes(path, change(File.ReadAllBytes(path)));
    }

    private static byte[] WithVersion(byte[] snapshot, int version)
    {
        BinaryPrimitives.WriteInt32LittleEndian(snapshot.AsSpan(ScanHistoryFormat.Magic.Length), version);
        return snapshot;
    }

    private static byte[] Apply(Damage damage, byte[] snapshot)
    {
        switch (damage)
        {
            case Damage.TruncatedBody:
                return snapshot[..(snapshot.Length / 2)];
            case Damage.FlippedBodyByte:
                snapshot[snapshot.Length - (snapshot.Length / 4)] ^= 0xFF;
                return snapshot;
            case Damage.FlippedChecksum:
                snapshot[^1] ^= 0xFF;
                return snapshot;
            case Damage.UnknownVersion:
                return WithVersion(snapshot, ScanHistoryFormat.Version + 1);
            default:
                throw new ArgumentOutOfRangeException(nameof(damage), damage, null);
        }
    }

    // Laid out as version 1 wrote it, with nothing after the scan time: b.bin of 50 bytes and docs\a.txt of 100.
    private static void WriteVersionOneSnapshot(string path)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using (var header = new BinaryWriter(file, Encoding.UTF8, true))
        {
            header.Write(ScanHistoryFormat.Magic);
            header.Write(VersionOne);
            ScanHistoryFormat.WriteText(header, RootPath);
            header.Write(firstScan.UtcTicks);
        }

        using var body = new BinaryWriter(new ZLibStream(file, CompressionLevel.Fastest));
        WriteDirectory(body, "data", 2);
        WriteFile(body, "b.bin", 50);
        WriteDirectory(body, "docs", 1);
        WriteFile(body, "a.txt", 100);
    }

    private static void WriteDirectory(BinaryWriter body, string name, int childCount)
    {
        body.Write(ScanHistoryFormat.DirectoryKind);
        ScanHistoryFormat.WriteText(body, name);
        body.Write7BitEncodedInt(childCount);
    }

    private static void WriteFile(BinaryWriter body, string name, long size)
    {
        body.Write(ScanHistoryFormat.FileKind);
        ScanHistoryFormat.WriteText(body, name);
        body.Write7BitEncodedInt64(size);
    }

    // Siblings of equal size have no fixed order, so children are matched by name; free and hidden space must be gone.
    private static void AssertSameTree(FileNode expected, FileNode actual)
    {
        var pending = new Stack<(FileNode Expected, FileNode Actual)>();
        pending.Push((expected, actual));
        while (pending.Count > 0)
        {
            var (expectedNode, actualNode) = pending.Pop();
            var expectedChildren = SortByName(expectedNode.Children.Where(child => !child.IsSynthetic));
            var actualChildren = SortByName(actualNode.Children);
            Assert.Equal(expectedChildren.Select(Describe), actualChildren.Select(Describe));
            foreach (var pair in expectedChildren.Zip(actualChildren))
            {
                pending.Push(pair);
            }
        }
    }

    private static FileNode[] SortByName(IEnumerable<FileNode> nodes)
    {
        return nodes.OrderBy(node => node.Name, StringComparer.Ordinal).ToArray();
    }

    private static (string Name, bool IsDirectory, long Size, long FileCount) Describe(FileNode node)
    {
        return (node.Name, node.IsDirectory, node.Size, node.FileCount);
    }

    private static void AssertHasNoScanOnlyFacts(FileNode node)
    {
        Assert.False(node.IsSynthetic);
        Assert.False(node.IsCloudOnly);
        Assert.False(node.IsHardLinkDuplicate);
        Assert.False(node.AccessDenied);
        Assert.Equal(DateTime.MinValue, node.LastModified);
    }
}
