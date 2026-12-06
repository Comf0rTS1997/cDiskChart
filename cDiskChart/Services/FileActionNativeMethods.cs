using System.Runtime.InteropServices;

namespace cDiskChart.Services;

internal static class FileActionNativeMethods
{
    public const uint ShellObjectFilePath = 0x0002;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHObjectProperties", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShObjectProperties(IntPtr ownerWindow, uint objectType, string objectName, string? propertyPage);
}
