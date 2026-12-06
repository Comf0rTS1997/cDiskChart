using System.Windows;

namespace cDiskChart.Shell;

/// <summary>Fluent restyles controls, title bar and Mica itself, so only ThemeMode is switched here.</summary>
public sealed class ThemeService : IThemeService
{
    private readonly Application application;

    public ThemeService(Application application)
    {
        this.application = application;
        Mode = FromThemeMode(application.ThemeMode);
    }

    public ShellThemeMode Mode { get; private set; }

    public void SetMode(ShellThemeMode mode)
    {
        Mode = mode;
        application.ThemeMode = ToThemeMode(mode);
    }

    private static ThemeMode ToThemeMode(ShellThemeMode mode)
    {
        return mode switch
        {
            ShellThemeMode.Light => ThemeMode.Light,
            ShellThemeMode.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }

    private static ShellThemeMode FromThemeMode(ThemeMode mode)
    {
        if (mode == ThemeMode.Light)
        {
            return ShellThemeMode.Light;
        }

        return mode == ThemeMode.Dark ? ShellThemeMode.Dark : ShellThemeMode.System;
    }
}
