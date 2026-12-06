using System.Collections;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace cDiskChart.Controls;

/// <summary>Frosts its child like Windows 11 acrylic, blurred, tinted and lightly grained; raising Clarity to 1 clears all three away.</summary>
public sealed class AcrylicLayer : FrameworkElement
{
    public static readonly DependencyProperty ChildProperty = DependencyProperty.Register(
        nameof(Child), typeof(UIElement), typeof(AcrylicLayer), new FrameworkPropertyMetadata(null, OnChildChanged));

    public static readonly DependencyProperty BlurRadiusProperty = DependencyProperty.Register(
        nameof(BlurRadius), typeof(double), typeof(AcrylicLayer), new FrameworkPropertyMetadata(0.0, OnFrostChanged));

    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Brush), typeof(AcrylicLayer), new FrameworkPropertyMetadata(null, OnTintChanged));

    public static readonly DependencyProperty NoiseOpacityProperty = DependencyProperty.Register(
        nameof(NoiseOpacity), typeof(double), typeof(AcrylicLayer), new FrameworkPropertyMetadata(0.0, OnFrostChanged));

    /// <summary>0 is fully frosted, 1 shows the child as it is.</summary>
    public static readonly DependencyProperty ClarityProperty = DependencyProperty.Register(
        nameof(Clarity), typeof(double), typeof(AcrylicLayer), new FrameworkPropertyMetadata(0.0, OnFrostChanged));

    private const double Clear = 1.0;

    // The child is cached as a bitmap, so the blur re-runs on a texture and the child only re-renders when it changes.
    private readonly Decorator cache = new() { CacheMode = new BitmapCache() };
    private readonly Decorator frosted = new();
    private readonly Border tint = new();
    private readonly Border grain = new() { Background = AcrylicLayerNoise.Brush };
    private readonly BlurEffect blur = new() { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };

    public AcrylicLayer()
    {
        frosted.Child = cache;
        foreach (var layer in new FrameworkElement[] { frosted, tint, grain })
        {
            AddVisualChild(layer);
            AddLogicalChild(layer);
        }

        // The blur spreads past the child's edges, so it is kept inside the layer.
        ClipToBounds = true;

        // Frosted content is a backdrop only, so the keyboard never tabs into it.
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);
        ApplyFrost();
    }

    public UIElement? Child
    {
        get => (UIElement?)GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    public double BlurRadius
    {
        get => (double)GetValue(BlurRadiusProperty);
        set => SetValue(BlurRadiusProperty, value);
    }

    public Brush? Tint
    {
        get => (Brush?)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    public double NoiseOpacity
    {
        get => (double)GetValue(NoiseOpacityProperty);
        set => SetValue(NoiseOpacityProperty, value);
    }

    public double Clarity
    {
        get => (double)GetValue(ClarityProperty);
        set => SetValue(ClarityProperty, value);
    }

    protected override int VisualChildrenCount => 3;

    protected override IEnumerator LogicalChildren => new FrameworkElement[] { frosted, tint, grain }.GetEnumerator();

    protected override Visual GetVisualChild(int index)
    {
        return index switch
        {
            0 => frosted,
            1 => tint,
            2 => grain,
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new AcrylicLayerAutomationPeer(this);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        frosted.Measure(availableSize);
        tint.Measure(availableSize);
        grain.Measure(availableSize);
        return frosted.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var bounds = new Rect(finalSize);
        frosted.Arrange(bounds);
        tint.Arrange(bounds);
        grain.Arrange(bounds);
        return finalSize;
    }

    private static void OnChildChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AcrylicLayer)d).cache.Child = (UIElement?)e.NewValue;
    }

    private static void OnTintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AcrylicLayer)d).tint.Background = (Brush?)e.NewValue;
    }

    private static void OnFrostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AcrylicLayer)d).ApplyFrost();
    }

    // A cleared layer drops the effect altogether, so the child renders as crisply and cheaply as without the layer.
    private void ApplyFrost()
    {
        var frost = Clear - Math.Clamp(Clarity, 0, Clear);
        var radius = BlurRadius * frost;
        blur.Radius = radius;
        frosted.Effect = radius > 0 ? blur : null;
        tint.Opacity = frost;
        grain.Opacity = NoiseOpacity * frost;
    }
}
