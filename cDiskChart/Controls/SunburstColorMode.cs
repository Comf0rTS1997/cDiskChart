namespace cDiskChart.Controls;

public enum SunburstColorMode
{
    /// <summary>Default: a hue per top-level folder keeps neighbouring folders apart.</summary>
    Branch,

    /// <summary>Colours folders by their dominant file type so the wheel shows what fills them.</summary>
    Category,
}
