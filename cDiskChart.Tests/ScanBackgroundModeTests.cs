using cDiskChart.Scanning;

namespace cDiskChart.Tests;

/// <summary>Each case runs on its own thread, so a failure can never leave a pool thread throttled.</summary>
public sealed class ScanBackgroundModeTests
{
    [Fact]
    public async Task Enter_KeepsTheThreadInBackgroundModeUntilDisposed()
    {
        var states = await RunOnDedicatedThreadAsync(() =>
        {
            var before = ScanTestNativeMethods.IsThreadInBackgroundMode();
            bool inside;
            using (ScanBackgroundMode.Enter())
            {
                inside = ScanTestNativeMethods.IsThreadInBackgroundMode();
            }

            return (Before: before, Inside: inside, After: ScanTestNativeMethods.IsThreadInBackgroundMode());
        });

        Assert.False(states.Before);
        Assert.True(states.Inside);
        Assert.False(states.After);
    }

    [Fact]
    public async Task Enter_ToleratesNestingAndOnlyTheOuterScopeLeaves()
    {
        var states = await RunOnDedicatedThreadAsync(() =>
        {
            var outer = ScanBackgroundMode.Enter();
            var inner = ScanBackgroundMode.Enter();
            inner.Dispose();
            var afterInner = ScanTestNativeMethods.IsThreadInBackgroundMode();
            outer.Dispose();
            return (AfterInner: afterInner, AfterOuter: ScanTestNativeMethods.IsThreadInBackgroundMode());
        });

        Assert.True(states.AfterInner);
        Assert.False(states.AfterOuter);
    }

    [Fact]
    public async Task Dispose_OnAnotherThreadThrowsInsteadOfLeavingTheOwnerThrottled()
    {
        var mode = await RunOnDedicatedThreadAsync(ScanBackgroundMode.Enter);

        Assert.Throws<InvalidOperationException>(() => mode.Dispose());
    }

    [Fact]
    public async Task Dispose_OfADefaultScopeDoesNothing()
    {
        var inBackground = await RunOnDedicatedThreadAsync(() =>
        {
            default(ScanBackgroundMode).Dispose();
            return ScanTestNativeMethods.IsThreadInBackgroundMode();
        });

        Assert.False(inBackground);
    }

    private static Task<T> RunOnDedicatedThreadAsync<T>(Func<T> work)
    {
        return Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
}
