using cDiskChart.Services;

namespace cDiskChart.Tests;

/// <summary>Uses fake volumes so the filtering rules are tested without enumerating this machine's drives.</summary>
public sealed class DriveServiceTests
{
    private const long Total = 1000;
    private const long Free = 400;
    private const string DataLabel = "Data";

    [Fact]
    public void GetDrives_KeepsReadyFixedAndRemovableDrivesWithTheirSpace()
    {
        var service = CreateService(
            new FakeVolume(@"X:\", DriveType.Fixed, true, DataLabel),
            new FakeVolume(@"Y:\", DriveType.Removable, true, DataLabel));

        var drives = service.GetDrives();

        Assert.Equal(
            new[]
            {
                new DriveEntry(@"X:\", DataLabel, Total, Free, nameof(DriveType.Fixed)),
                new DriveEntry(@"Y:\", DataLabel, Total, Free, nameof(DriveType.Removable)),
            },
            drives);
    }

    [Theory]
    [InlineData(DriveType.Fixed, "Local Disk")]
    [InlineData(DriveType.Removable, "Removable Disk")]
    public void GetDrives_NamesUnlabelledDrivesByKind(DriveType driveType, string expectedLabel)
    {
        var service = CreateService(new FakeVolume(@"X:\", driveType, true, " "));

        Assert.Equal(expectedLabel, Assert.Single(service.GetDrives()).Label);
    }

    [Theory]
    [InlineData(DriveType.Network, true)]
    [InlineData(DriveType.CDRom, true)]
    [InlineData(DriveType.Ram, true)]
    [InlineData(DriveType.Fixed, false)]
    public void GetDrives_SkipsOtherKindsAndDrivesThatAreNotReady(DriveType driveType, bool isReady)
    {
        var service = CreateService(new FakeVolume(@"X:\", driveType, isReady, DataLabel));

        Assert.Empty(service.GetDrives());
    }

    [Fact]
    public void GetDrives_SkipsDrivesThatFailAfterReportingReady()
    {
        var service = CreateService(
            new FakeVolume(@"X:\", DriveType.Removable, true, DataLabel) { Failure = new IOException("Ejected.") },
            new FakeVolume(@"Y:\", DriveType.Fixed, true, DataLabel) { Failure = new UnauthorizedAccessException("Locked.") },
            new FakeVolume(@"Z:\", DriveType.Fixed, true, DataLabel));

        Assert.Equal(@"Z:\", Assert.Single(service.GetDrives()).Root);
    }

    private static DriveService CreateService(params IDriveVolume[] volumes)
    {
        return new DriveService(() => volumes);
    }

    private sealed class FakeVolume : IDriveVolume
    {
        private readonly string label;

        public FakeVolume(string name, DriveType driveType, bool isReady, string label)
        {
            Name = name;
            DriveType = driveType;
            IsReady = isReady;
            this.label = label;
        }

        public Exception? Failure { get; init; }

        public string Name { get; }

        public DriveType DriveType { get; }

        public bool IsReady { get; }

        public string VolumeLabel => Failure == null ? label : throw Failure;

        public long TotalSize => Total;

        public long AvailableFreeSpace => Free;
    }
}
