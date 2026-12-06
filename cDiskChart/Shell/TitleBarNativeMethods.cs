using System.ComponentModel;
using System.Runtime.InteropServices;

namespace cDiskChart.Shell;

internal static class TitleBarNativeMethods
{
    private const int DwmCaptionButtonBounds = 5;
    private const uint MonitorDefaultToNearest = 2;

    /// <summary>Where DWM draws the caption buttons, relative to the window rectangle, in device pixels.</summary>
    public static NativeRect GetCaptionButtonBounds(IntPtr window)
    {
        var result = DwmGetWindowAttribute(window, DwmCaptionButtonBounds, out var bounds, Marshal.SizeOf<NativeRect>());
        Marshal.ThrowExceptionForHR(result);
        return bounds;
    }

    public static NativeRect GetWindowBounds(IntPtr window)
    {
        if (!GetWindowRect(window, out var bounds))
        {
            throw new Win32Exception();
        }

        return bounds;
    }

    public static NativeRect GetClientBounds(IntPtr window)
    {
        if (!GetClientRect(window, out var bounds))
        {
            throw new Win32Exception();
        }

        return bounds;
    }

    /// <summary>The work area of the monitor the window is on, in screen device pixels.</summary>
    public static NativeRect GetWorkArea(IntPtr window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, MonitorDefaultToNearest), ref info))
        {
            throw new Win32Exception();
        }

        return info.WorkArea;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public uint Flags;
    }
}
