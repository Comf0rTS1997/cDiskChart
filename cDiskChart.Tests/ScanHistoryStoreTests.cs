using System.Buffers.Binary;
using cDiskChart.History;
using cDiskChart.Models;
using Tree = cDiskChart.Tests.SunburstTestTree;

namespace cDiskChart.Tests;

public sealed class ScanHistoryStoreTests
{
    private const string RootPath = @"X:\data";
    private const int CorruptFolders = 20;
    private const int CorruptFilesPerFolder = 50;
    private const int ConcurrentCalls = 8;
    private static readonly DateTimeOffset firstScan = new(2026, 3, 1, 8, 0, 0, TimeSpan.FromHours(2));
    private static readonly DateTimeOffset secondScan = new(2026, 3, 2, 9, 30, 0, TimeSpan.FromHours(-5));
    private static readonly DateTimeOffset thirdScan = new(2026, 3, 3, 10, 0, 0, TimeSpan.Zero);

    public enum Damage
    {
        Empty,
        Garbage,
        Truncated,
        FlippedBodyByte,
        UnknownVersion,
    }

    [Fact]
    public void CompareAndSave_FirstScanReturnsNullAndCreatesOneSnapshot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        Assert.False(Directory.Exists(ScanHistoryTestTree.GetStorePath(directory)));

        var diff = store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 10)), firstScan, CancellationToken.None);

        Assert.Null(diff);
        Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
        Assert.Empty(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.TemporaryExtension));
    }

    [Fact]
    public void CompareAndSave_ReturnsPreviousScanTimeAndReplacesTheBaseline()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 10)), firstScan, CancellationToken.None);

        var second = store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 30)), secondScan, CancellationToken.None);
        var third = store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 35)), thirdScan, CancellationToken.None);

        Assert.NotNull(second);
        Assert.Equal(firstScan, second.PreviousScannedAt);
        Assert.Equal(firstScan.UtcTicks, second.PreviousScannedAt.UtcTicks);
        Assert.Equal(20, second.Root.Size);
        Assert.NotNull(third);
        Assert.Equal(secondScan, third.PreviousScannedAt);
        Assert.Equal(5, third.Root.Size);
        Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
    }

    [Fact]
    public void CompareAndSave_KeepsOneSnapshotPerRootIgnoringCaseAndTrailingSeparator()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(@"X:\Data\", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);

        var sameRoot = store.CompareAndSave(Tree.Root(@"x:\data", Tree.File("a.bin", 15)), secondScan, CancellationToken.None);
        var otherRoot = store.CompareAndSave(Tree.Root(@"X:\other", Tree.File("a.bin", 15)), secondScan, CancellationToken.None);

        Assert.NotNull(sameRoot);
        Assert.Equal(5, sameRoot.Root.Size);
        Assert.Null(otherRoot);
        Assert.Equal(2, ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension).Length);
    }

    [Fact]
    public void CompareAndSave_RejectsASnapshotSavedForAnotherRoot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(@"X:\one", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        var oneSnapshot = Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
        store.CompareAndSave(Tree.Root(@"X:\two", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        var twoSnapshot = Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension), path => path != oneSnapshot);
        File.Copy(oneSnapshot, twoSnapshot, true);

        var diff = store.CompareAndSave(Tree.Root(@"X:\two", Tree.File("a.bin", 20)), secondScan, CancellationToken.None);
        var recovered = store.CompareAndSave(Tree.Root(@"X:\two", Tree.File("a.bin", 25)), thirdScan, CancellationToken.None);

        Assert.Null(diff);
        Assert.NotNull(recovered);
        Assert.Equal(5, recovered.Root.Size);
    }

    [Fact]
    public void CompareAndSave_RejectsAFileRoot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);

        Assert.Throws<ArgumentException>(() => store.CompareAndSave(Tree.File("a.bin", 1), firstScan, CancellationToken.None));
    }

    [Fact]
    public void Clear_DeletesSnapshotsSoTheNextScanHasNoBaseline()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        store.CompareAndSave(Tree.Root(@"X:\other", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        var strayTemporary = Path.Combine(ScanHistoryTestTree.GetStorePath(directory), "stray" + ScanHistorySnapshot.TemporaryExtension);
        File.WriteAllBytes(strayTemporary, new byte[1]);

        store.Clear();

        Assert.Empty(Directory.GetFiles(ScanHistoryTestTree.GetStorePath(directory)));
        Assert.Null(store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 20)), secondScan, CancellationToken.None));
    }

    [Fact]
    public void Clear_BeforeAnySaveDoesNothing()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);

        store.Clear();

        Assert.False(Directory.Exists(ScanHistoryTestTree.GetStorePath(directory)));
    }

    [Fact]
    public void Forget_DeletesOnlyThatRootsSnapshotSoItsNextScanHasNoBaseline()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        store.CompareAndSave(Tree.Root(@"X:\other", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);

        store.Forget(@"x:\DATA\");

        Assert.Equal(@"X:\other", Assert.Single(store.ListSaved()).RootPath);
        Assert.Null(store.Load(RootPath, CancellationToken.None));
        Assert.Null(store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 20)), secondScan, CancellationToken.None));
    }

    [Fact]
    public void Forget_WithoutASnapshotOfThatRoot_DeletesNothing()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(@"X:\other", Tree.File("a.bin", 10)), firstScan, CancellationToken.None);

        store.Forget(RootPath);

        Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
    }

    [Fact]
    public void Forget_BeforeAnySaveDoesNothing()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);

        store.Forget(RootPath);

        Assert.False(Directory.Exists(ScanHistoryTestTree.GetStorePath(directory)));
    }

    [Theory]
    [InlineData(Damage.Empty)]
    [InlineData(Damage.Garbage)]
    [InlineData(Damage.Truncated)]
    [InlineData(Damage.FlippedBodyByte)]
    [InlineData(Damage.UnknownVersion)]
    public void CompareAndSave_TreatsADamagedSnapshotAsNoBaselineAndRecovers(Damage damage)
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(CreateWideTree(1), firstScan, CancellationToken.None);
        var snapshot = Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
        File.WriteAllBytes(snapshot, Apply(damage, File.ReadAllBytes(snapshot)));

        var damagedDiff = store.CompareAndSave(CreateWideTree(2), secondScan, CancellationToken.None);
        var recovered = store.CompareAndSave(CreateWideTree(3), thirdScan, CancellationToken.None);

        Assert.Null(damagedDiff);
        Assert.NotNull(recovered);
        Assert.Equal(secondScan, recovered.PreviousScannedAt);
        Assert.Equal(CorruptFolders * CorruptFilesPerFolder, recovered.Root.Size);
        Assert.Single(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.Extension));
        Assert.Empty(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.TemporaryExtension));
    }

    [Fact]
    public void CompareAndSave_CancelledLeavesThePreviousSnapshotUsable()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 10)), firstScan, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 99)), secondScan, cancellation.Token));
        var diff = store.CompareAndSave(Tree.Root(RootPath, Tree.File("a.bin", 30)), thirdScan, CancellationToken.None);

        Assert.Empty(ScanHistoryTestTree.GetFiles(directory, ScanHistorySnapshot.TemporaryExtension));
        Assert.NotNull(diff);
        Assert.Equal(firstScan, diff.PreviousScannedAt);
        Assert.Equal(20, diff.Root.Size);
    }

    [Fact]
    public async Task CompareAndSave_ConcurrentCallsAndClearNeverCorruptTheSnapshot()
    {
        using var directory = new ScanTestDirectory();
        var store = ScanHistoryTestTree.CreateStore(directory);
        var calls = Enumerable.Range(1, ConcurrentCalls).Select(generation => Task.Run(() =>
        {
            store.CompareAndSave(CreateWideTree(generation), firstScan, CancellationToken.None);
            store.Clear();
        }));

        await Task.WhenAll(calls);
        store.CompareAndSave(CreateWideTree(1), firstScan, CancellationToken.None);
        var diff = store.CompareAndSave(CreateWideTree(2), secondScan, CancellationToken.None);

        Assert.NotNull(diff);
        Assert.Equal(CorruptFolders * CorruptFilesPerFolder, diff.Root.Size);
    }

    // Every file grows by one byte per generation.
    private static FileNode CreateWideTree(int generation)
    {
        return ScanHistoryTestTree.Wide(RootPath, CorruptFolders, CorruptFilesPerFolder, (folder, file) => (folder * 1000) + file + generation);
    }

    private static byte[] Apply(Damage damage, byte[] snapshot)
    {
        switch (damage)
        {
            case Damage.Empty:
                return Array.Empty<byte>();
            case Damage.Garbage:
                return Enumerable.Range(0, snapshot.Length).Select(index => (byte)(index * 31)).ToArray();
            case Damage.Truncated:
                return snapshot[..(snapshot.Length / 2)];
            case Damage.FlippedBodyByte:
                snapshot[snapshot.Length - (snapshot.Length / 4)] ^= 0xFF;
                return snapshot;
            case Damage.UnknownVersion:
                BinaryPrimitives.WriteInt32LittleEndian(snapshot.AsSpan(ScanHistoryFormat.Magic.Length), ScanHistoryFormat.Version + 1);
                return snapshot;
            default:
                throw new ArgumentOutOfRangeException(nameof(damage), damage, null);
        }
    }
}
