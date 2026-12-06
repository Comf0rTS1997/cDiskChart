namespace cDiskChart.Controls;

/// <summary>One bundle so a restyle always sees a consistent filter, matches and colour mode.</summary>
internal sealed record SunburstStyleContext(SunburstFilter Filter, SunburstMatchIndex? Matches, SunburstColorMode ColorMode, SunburstCategoryCache CategoryCache);
