using System.Windows.Input;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>Each theme option is a radio button, so checking one applies its mode at once.</summary>
public sealed class SettingsViewModel : ShellDialogViewModel
{
    private const string DialogTitle = "Settings";

    private readonly IThemeService theme;

    public SettingsViewModel(IThemeService theme, ICommand clearScanHistoryCommand)
    {
        this.theme = theme;
        ClearScanHistoryCommand = clearScanHistoryCommand;
    }

    public override string Title => DialogTitle;

    public bool IsSystemTheme
    {
        get => theme.Mode == ShellThemeMode.System;
        set => SelectTheme(ShellThemeMode.System, value);
    }

    public bool IsLightTheme
    {
        get => theme.Mode == ShellThemeMode.Light;
        set => SelectTheme(ShellThemeMode.Light, value);
    }

    public bool IsDarkTheme
    {
        get => theme.Mode == ShellThemeMode.Dark;
        set => SelectTheme(ShellThemeMode.Dark, value);
    }

    /// <summary>The shell's command, which confirms first and is disabled while a scan runs.</summary>
    public ICommand ClearScanHistoryCommand { get; }

    private void SelectTheme(ShellThemeMode mode, bool isChecked)
    {
        // Unchecking is only the radio group reacting to another option, never a choice of its own.
        if (!isChecked || theme.Mode == mode)
        {
            return;
        }

        theme.SetMode(mode);
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
    }
}
