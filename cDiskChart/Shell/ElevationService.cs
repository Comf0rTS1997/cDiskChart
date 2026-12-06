using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows;

namespace cDiskChart.Shell;

public sealed class ElevationService : IElevationService
{
    private const int ErrorCancelled = 1223;
    private const string RunAsVerb = "runas";
    private const string DotnetHostName = "dotnet";
    private const string QuotedArgumentFormat = "\"{0}\"";

    private readonly Application application;

    public ElevationService(Application application)
    {
        this.application = application;
        IsElevated = DetectElevation();
    }

    public bool IsElevated { get; }

    public bool TryRestartElevated()
    {
        var startInfo = CreateRestartInfo();
        try
        {
            Process.Start(startInfo)?.Dispose();
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            // The user chose No on the UAC prompt, so this instance simply keeps running.
            return false;
        }

        application.Shutdown();
        return true;
    }

    private static ProcessStartInfo CreateRestartInfo()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The executable path of this process is unknown.");
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = true,
            Verb = RunAsVerb,
        };

        // Under "dotnet app.dll" the process is the shared host, which needs the app dll as its argument.
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), DotnetHostName, StringComparison.OrdinalIgnoreCase))
        {
            var assembly = Assembly.GetEntryAssembly()?.Location ?? throw new InvalidOperationException("The application assembly path is unknown.");
            startInfo.Arguments = string.Format(CultureInfo.InvariantCulture, QuotedArgumentFormat, assembly);
        }

        return startInfo;
    }

    private static bool DetectElevation()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
