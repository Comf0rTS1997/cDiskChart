using cDiskChart.Scanning;

namespace cDiskChart.Tests;

/// <summary>Synchronous progress sink; Progress&lt;T&gt; would post reports after the scan task completes.</summary>
internal sealed class ScanRecordingProgress : IProgress<ScanProgress>
{
    private readonly object gate = new();
    private ScanProgress? last;
    private int reportCount;

    public ScanProgress? Last
    {
        get
        {
            lock (gate)
            {
                return last;
            }
        }
    }

    public int ReportCount
    {
        get
        {
            lock (gate)
            {
                return reportCount;
            }
        }
    }

    public void Report(ScanProgress value)
    {
        lock (gate)
        {
            last = value;
            reportCount++;
        }
    }
}
