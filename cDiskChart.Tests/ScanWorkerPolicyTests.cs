using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class ScanWorkerPolicyTests
{
    private const int SeekPenaltyWorkers = 2;
    private const int UnknownDriveWorkers = 4;
    private const int UndefinedKind = 99;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(16)]
    [InlineData(128)]
    public void SeekPenalty_UsesTwoWorkersOnAnyMachine(int processorCount)
    {
        Assert.Equal(SeekPenaltyWorkers, ScanWorkerPolicy.GetWorkerCount(ScanDriveKind.SeekPenalty, processorCount));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(7, 7)]
    [InlineData(8, 8)]
    [InlineData(9, 8)]
    [InlineData(128, 8)]
    public void NoSeekPenalty_FollowsTheProcessorCountClampedToTwoThroughEight(int processorCount, int expected)
    {
        Assert.Equal(expected, ScanWorkerPolicy.GetWorkerCount(ScanDriveKind.NoSeekPenalty, processorCount));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(16)]
    [InlineData(128)]
    public void Unknown_UsesFourWorkersOnAnyMachine(int processorCount)
    {
        Assert.Equal(UnknownDriveWorkers, ScanWorkerPolicy.GetWorkerCount(ScanDriveKind.Unknown, processorCount));
    }

    [Fact]
    public void GetWorkerCount_RejectsAnUndefinedKind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScanWorkerPolicy.GetWorkerCount((ScanDriveKind)UndefinedKind, 1));
    }

    [Fact]
    public void GetWorkerCount_RejectsZeroProcessors()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScanWorkerPolicy.GetWorkerCount(ScanDriveKind.NoSeekPenalty, 0));
    }
}
