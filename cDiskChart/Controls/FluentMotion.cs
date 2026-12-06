using System.Windows;
using System.Windows.Media.Animation;

namespace cDiskChart.Controls;

/// <summary>The app's one motion curve and pace, so morphs and page transitions move alike.</summary>
internal static class FluentMotion
{
    private const double NormalMilliseconds = 300;

    // Fluent's fast-out-slow-in curve, the one WinUI controls use to settle into a new state.
    private const double SplineX1 = 0.0;
    private const double SplineY1 = 0.0;
    private const double SplineX2 = 0.0;
    private const double SplineY2 = 1.0;

    public static readonly TimeSpan NormalDuration = TimeSpan.FromMilliseconds(NormalMilliseconds);

    private static readonly KeySpline spline = CreateSpline();

    /// <summary>False when Windows asks for no client-area animation, so callers snap instead.</summary>
    public static bool IsEnabled => SystemParameters.ClientAreaAnimation;

    /// <summary>Eases from the animated property's current value to the target, so a replaced animation carries on from where it stood.</summary>
    public static DoubleAnimationUsingKeyFrames Ease(double target, TimeSpan duration)
    {
        return Ease(new[] { target }, duration);
    }

    /// <summary>Eases through each target in turn, one step each, so a two-phase transition runs both phases on the same curve.</summary>
    public static DoubleAnimationUsingKeyFrames Ease(IReadOnlyList<double> targets, TimeSpan stepDuration)
    {
        var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromTicks(stepDuration.Ticks * targets.Count) };
        for (var index = 0; index < targets.Count; index++)
        {
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(targets[index], KeyTime.FromTimeSpan(TimeSpan.FromTicks(stepDuration.Ticks * (index + 1))), spline));
        }

        return animation;
    }

    private static KeySpline CreateSpline()
    {
        var created = new KeySpline(SplineX1, SplineY1, SplineX2, SplineY2);
        created.Freeze();
        return created;
    }
}
