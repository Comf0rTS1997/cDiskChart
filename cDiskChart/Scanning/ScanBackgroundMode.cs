using System.ComponentModel;
using System.Runtime.InteropServices;

namespace cDiskChart.Scanning;

/// <summary>Lowers the calling thread's I/O, memory and CPU priority; wrap only synchronous work, since an await would hop threads.</summary>
internal readonly struct ScanBackgroundMode : IDisposable
{
    private readonly bool entered;
    private readonly int ownerThreadId;

    private ScanBackgroundMode(int ownerThreadId)
    {
        entered = true;
        this.ownerThreadId = ownerThreadId;
    }

    /// <summary>Enters background mode on the calling thread; an already-background thread stays owned by its outer scope.</summary>
    public static ScanBackgroundMode Enter()
    {
        if (ScanNativeMethods.SetThreadPriority(ScanNativeMethods.GetCurrentThread(), ScanNativeMethods.ThreadModeBackgroundBegin))
        {
            return new ScanBackgroundMode(Environment.CurrentManagedThreadId);
        }

        var error = Marshal.GetLastPInvokeError();
        if (error == ScanNativeMethods.ErrorThreadModeAlreadyBackground)
        {
            return default;
        }

        throw new Win32Exception(error);
    }

    /// <summary>Leaves background mode on the thread that entered it.</summary>
    public void Dispose()
    {
        if (!entered)
        {
            return;
        }

        // Ending the mode from another thread would silently leave the owner thread throttled.
        if (Environment.CurrentManagedThreadId != ownerThreadId)
        {
            throw new InvalidOperationException("Background mode must be left on the thread that entered it.");
        }

        if (ScanNativeMethods.SetThreadPriority(ScanNativeMethods.GetCurrentThread(), ScanNativeMethods.ThreadModeBackgroundEnd))
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        if (error != ScanNativeMethods.ErrorThreadModeNotBackground)
        {
            throw new Win32Exception(error);
        }
    }
}
