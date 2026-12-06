using Microsoft.Win32.SafeHandles;

namespace cDiskChart.Scanning;

/// <summary>Returns 0 or a Win32 error; a delegate so tests can inject failures mid-directory.</summary>
internal delegate int ScanDirectoryQuery(SafeFileHandle directory, byte[] buffer);
