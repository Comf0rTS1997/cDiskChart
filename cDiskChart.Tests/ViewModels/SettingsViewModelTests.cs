using cDiskChart.Mvvm;
using cDiskChart.Shell;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class SettingsViewModelTests
{
    private readonly ViewModelTestTheme theme = new();

    [Fact]
    public void ThemeOptions_ReflectTheCurrentMode()
    {
        theme.SetMode(ShellThemeMode.Light);

        var settings = CreateSettings();

        Assert.False(settings.IsSystemTheme);
        Assert.True(settings.IsLightTheme);
        Assert.False(settings.IsDarkTheme);
    }

    [Fact]
    public void CheckingAnOption_SetsTheModeAndRefreshesEveryOption()
    {
        var settings = CreateSettings();
        var changed = new List<string?>();
        settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        settings.IsLightTheme = true;

        Assert.Equal(ShellThemeMode.Light, theme.Mode);
        Assert.Equal(new[] { nameof(SettingsViewModel.IsSystemTheme), nameof(SettingsViewModel.IsLightTheme), nameof(SettingsViewModel.IsDarkTheme) }, changed);
    }

    [Fact]
    public void UncheckingAnOption_LeavesTheModeAsItIs()
    {
        theme.SetMode(ShellThemeMode.Dark);
        var settings = CreateSettings();

        settings.IsDarkTheme = false;

        Assert.Equal(ShellThemeMode.Dark, theme.Mode);
        Assert.True(settings.IsDarkTheme);
    }

    [Fact]
    public void Title_IsSettings()
    {
        Assert.Equal("Settings", CreateSettings().Title);
    }

    private SettingsViewModel CreateSettings()
    {
        return new SettingsViewModel(theme, new MvvmRelayCommand(NoOp));
    }

    private static void NoOp()
    {
    }
}
