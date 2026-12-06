namespace cDiskChart.Shell;

public interface IElevationService
{
    bool IsElevated { get; }

    /// <summary>Returns false when the user declines UAC, so the caller simply keeps running.</summary>
    bool TryRestartElevated();
}
