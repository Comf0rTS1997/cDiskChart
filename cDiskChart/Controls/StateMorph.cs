using System.Collections;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace cDiskChart.Controls;

/// <summary>Shows one of two states and morphs between them: the size eases across while the states fade and scale through each other.</summary>
public sealed class StateMorph : FrameworkElement
{
    public static readonly DependencyProperty PrimaryContentProperty = DependencyProperty.Register(
        nameof(PrimaryContent), typeof(UIElement), typeof(StateMorph), new FrameworkPropertyMetadata(null, OnPrimaryContentChanged));

    public static readonly DependencyProperty SecondaryContentProperty = DependencyProperty.Register(
        nameof(SecondaryContent), typeof(UIElement), typeof(StateMorph), new FrameworkPropertyMetadata(null, OnSecondaryContentChanged));

    public static readonly DependencyProperty IsSecondaryProperty = DependencyProperty.Register(
        nameof(IsSecondary), typeof(bool), typeof(StateMorph), new FrameworkPropertyMetadata(false, OnIsSecondaryChanged));

    private const double PrimaryProgress = 0.0;
    private const double SecondaryProgress = 1.0;

    // Runs from the primary state at 0 to the secondary at 1; animated, so every frame re-measures and re-blends both.
    private static readonly DependencyProperty progressProperty = DependencyProperty.Register(
        "Progress",
        typeof(double),
        typeof(StateMorph),
        new FrameworkPropertyMetadata(PrimaryProgress, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange, OnProgressChanged));

    private readonly StateMorphHost primaryHost = new();
    private readonly StateMorphHost secondaryHost = new();
    private int morphGeneration;

    public StateMorph()
    {
        foreach (var host in new[] { primaryHost, secondaryHost })
        {
            AddVisualChild(host);
            AddLogicalChild(host);
        }

        UpdateHosts();
    }

    public UIElement? PrimaryContent
    {
        get => (UIElement?)GetValue(PrimaryContentProperty);
        set => SetValue(PrimaryContentProperty, value);
    }

    public UIElement? SecondaryContent
    {
        get => (UIElement?)GetValue(SecondaryContentProperty);
        set => SetValue(SecondaryContentProperty, value);
    }

    public bool IsSecondary
    {
        get => (bool)GetValue(IsSecondaryProperty);
        set => SetValue(IsSecondaryProperty, value);
    }

    protected override int VisualChildrenCount => 2;

    protected override IEnumerator LogicalChildren => new[] { primaryHost, secondaryHost }.GetEnumerator();

    private double Progress => (double)GetValue(progressProperty);

    private bool IsMorphing => Progress is > PrimaryProgress and < SecondaryProgress;

    protected override Visual GetVisualChild(int index)
    {
        return index switch
        {
            0 => primaryHost,
            1 => secondaryHost,
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };
    }

    // An empty state takes the other one's size, so content appears in place instead of unrolling from nothing.
    protected override Size MeasureOverride(Size availableSize)
    {
        primaryHost.Measure(availableSize);
        secondaryHost.Measure(availableSize);
        var progress = Progress;
        var from = primaryHost.Child is null ? secondaryHost.DesiredSize : primaryHost.DesiredSize;
        var to = secondaryHost.Child is null ? from : secondaryHost.DesiredSize;
        return new Size(from.Width + ((to.Width - from.Width) * progress), from.Height + ((to.Height - from.Height) * progress));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        primaryHost.Arrange(primaryHost.SlotWithin(finalSize));
        secondaryHost.Arrange(secondaryHost.SlotWithin(finalSize));
        return finalSize;
    }

    // Mid-morph the larger state overhangs the interpolated size, so it is cut to the morph's bounds.
    protected override Geometry? GetLayoutClip(Size layoutSlotSize)
    {
        return IsMorphing ? new RectangleGeometry(new Rect(RenderSize)) : base.GetLayoutClip(layoutSlotSize);
    }

    private static void OnPrimaryContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((StateMorph)d).primaryHost.Child = (UIElement?)e.NewValue;
    }

    private static void OnSecondaryContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((StateMorph)d).secondaryHost.Child = (UIElement?)e.NewValue;
    }

    private static void OnIsSecondaryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((StateMorph)d).Switch();
    }

    private static void OnProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((StateMorph)d).UpdateHosts();
    }

    private void Switch()
    {
        UpdateHosts();
        HandOffFocus();
        MorphTo(IsSecondary ? SecondaryProgress : PrimaryProgress);
    }

    private void MorphTo(double target)
    {
        var distance = Math.Abs(target - Progress);
        if (!IsLoaded || !FluentMotion.IsEnabled || distance <= 0)
        {
            Settle(target);
            return;
        }

        // Snapshotting the current value lets a reversal start where the last morph stood; the shorter way back takes less time.
        var animation = FluentMotion.Ease(target, TimeSpan.FromTicks((long)(FluentMotion.NormalDuration.Ticks * distance)));
        var generation = ++morphGeneration;
        animation.Completed += (_, _) => OnMorphCompleted(generation, target);
        BeginAnimation(progressProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private void OnMorphCompleted(int generation, double target)
    {
        if (generation != morphGeneration)
        {
            return;
        }

        Settle(target);
    }

    // The base value goes first, so dropping the animation never shows the old value for a frame.
    private void Settle(double target)
    {
        morphGeneration++;
        SetValue(progressProperty, target);
        BeginAnimation(progressProperty, null);
        UpdateHosts();
    }

    private void UpdateHosts()
    {
        var progress = Progress;
        primaryHost.Present(SecondaryProgress - progress, !IsSecondary);
        secondaryHost.Present(progress, IsSecondary);
    }

    // Keyboard users stay in the row when the state they were in goes away.
    private void HandOffFocus()
    {
        var (from, to) = IsSecondary ? (primaryHost, secondaryHost) : (secondaryHost, primaryHost);
        if (!from.IsKeyboardFocusWithin)
        {
            return;
        }

        to.FocusFirst();
    }
}
