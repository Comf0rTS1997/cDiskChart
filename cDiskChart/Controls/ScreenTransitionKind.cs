namespace cDiskChart.Controls;

/// <summary>How a ScreenTransitionHost moves from one screen to the next.</summary>
internal enum ScreenTransitionKind
{
    /// <summary>The new screen simply replaces the old one.</summary>
    Instant,

    /// <summary>Into the drill screen: it grows into place and fades in over the fading old screen.</summary>
    DrillIn,

    /// <summary>Out of the drill screen: it shrinks back and fades away over the screen it returns to.</summary>
    DrillOut,

    /// <summary>Out of the drill screen into the screen it previewed: its overlays clear away, then the new screen fades in on top.</summary>
    Reveal,
}
