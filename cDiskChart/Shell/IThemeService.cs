namespace cDiskChart.Shell;

public interface IThemeService
{
    ShellThemeMode Mode { get; }

    /// <summary>Applies the mode at once; Fluent restyles every open window itself.</summary>
    void SetMode(ShellThemeMode mode);
}
