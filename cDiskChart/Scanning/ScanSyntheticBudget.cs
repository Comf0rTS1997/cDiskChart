namespace cDiskChart.Scanning;

/// <summary>Shared by every worker so the generated tree has exactly the requested directory count.</summary>
internal sealed class ScanSyntheticBudget
{
    private long remaining;

    public ScanSyntheticBudget(long directories)
    {
        remaining = directories;
    }

    public int Claim(int wanted)
    {
        while (true)
        {
            var available = Interlocked.Read(ref remaining);
            var granted = (int)Math.Min(wanted, available);
            if (granted == 0 || Interlocked.CompareExchange(ref remaining, available - granted, available) == available)
            {
                return granted;
            }
        }
    }
}
