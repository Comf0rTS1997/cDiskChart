namespace cDiskChart.Scanning;

/// <summary>Shared by the screen and the scan workers, so a paused walk stops before its next directory.</summary>
public sealed class ScanPauseGate : IDisposable
{
    private readonly ManualResetEventSlim running = new(true);

    public bool IsPaused => !running.IsSet;

    public void Pause()
    {
        running.Reset();
    }

    public void Resume()
    {
        running.Set();
    }

    public void Dispose()
    {
        running.Dispose();
    }

    /// <summary>Checks the token first, so a canceled worker leaves without touching the gate.</summary>
    internal void WaitWhilePaused(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (running.IsSet)
        {
            return;
        }

        running.Wait(token);
    }
}
