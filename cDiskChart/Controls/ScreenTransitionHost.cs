using System.Collections;
using System.Windows;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>Shows one screen at a time; only drilling into and out of the drill screen type animates, every other switch is instant.</summary>
public sealed partial class ScreenTransitionHost : FrameworkElement
{
    public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
        nameof(Content), typeof(object), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(null, OnContentChanged));

    /// <summary>Screens of this type are drilled into and out of; null keeps every switch instant.</summary>
    public static readonly DependencyProperty DrillContentTypeProperty = DependencyProperty.Register(
        nameof(DrillContentType), typeof(Type), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(null));

    /// <summary>Leaving a drill screen for a screen of this type unveils it, because the drill screen previews that screen.</summary>
    public static readonly DependencyProperty RevealContentTypeProperty = DependencyProperty.Register(
        nameof(RevealContentType), typeof(Type), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(null));

    /// <summary>Marks an overlay that fades and shrinks away while its screen unveils the next one; it takes over the element's RenderTransform.</summary>
    public static readonly DependencyProperty FadesOnRevealProperty = DependencyProperty.RegisterAttached(
        "FadesOnReveal", typeof(bool), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(false));

    // Inherited, so anything inside the leaving screen can follow the reveal without knowing the host.
    private static readonly DependencyPropertyKey revealProgressPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "RevealProgress", typeof(double), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.Inherits, OnRevealProgressChanged));

    private static readonly DependencyPropertyKey arrivesSettledPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "ArrivesSettled", typeof(bool), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Runs from 0 to 1 inside a drill screen while it unveils the next screen, so its frosting and overlays can clear away.</summary>
    public static readonly DependencyProperty RevealProgressProperty = revealProgressPropertyKey.DependencyProperty;

    /// <summary>True inside a screen arriving through a reveal: the screen beneath already showed its content, so it skips opening animations.</summary>
    public static readonly DependencyProperty ArrivesSettledProperty = arrivesSettledPropertyKey.DependencyProperty;

    // Back to front, so the screen drawn last is the one on top.
    private readonly List<ScreenTransitionPage> pages = new();
    private ScreenTransitionPage current;

    public ScreenTransitionHost()
    {
        current = new ScreenTransitionPage();
        AddPage(current, true);
    }

    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public Type? DrillContentType
    {
        get => (Type?)GetValue(DrillContentTypeProperty);
        set => SetValue(DrillContentTypeProperty, value);
    }

    public Type? RevealContentType
    {
        get => (Type?)GetValue(RevealContentTypeProperty);
        set => SetValue(RevealContentTypeProperty, value);
    }

    protected override int VisualChildrenCount => pages.Count;

    protected override IEnumerator LogicalChildren => pages.ToArray().GetEnumerator();

    public static bool GetFadesOnReveal(UIElement element)
    {
        return (bool)element.GetValue(FadesOnRevealProperty);
    }

    public static void SetFadesOnReveal(UIElement element, bool value)
    {
        element.SetValue(FadesOnRevealProperty, value);
    }

    public static double GetRevealProgress(DependencyObject element)
    {
        return (double)element.GetValue(RevealProgressProperty);
    }

    public static bool GetArrivesSettled(DependencyObject element)
    {
        return (bool)element.GetValue(ArrivesSettledProperty);
    }

    protected override Visual GetVisualChild(int index)
    {
        return pages[index];
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var page in pages)
        {
            page.Measure(availableSize);
        }

        return current.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var page in pages)
        {
            page.Arrange(new Rect(finalSize));
        }

        return finalSize;
    }

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ScreenTransitionHost)d).Switch(e.OldValue, e.NewValue);
    }

    // Fires on every element the inherited value reaches, so marked overlays fade with the reveal wherever they sit.
    private static void OnRevealProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || !GetFadesOnReveal(element))
        {
            return;
        }

        var reveal = (double)e.NewValue;
        if (element.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform();
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(CentreOrigin, CentreOrigin);
        }

        element.Opacity = Settled - reveal;
        scale.ScaleX = Settled + ((DrillScale - Settled) * reveal);
        scale.ScaleY = scale.ScaleX;
    }

    // Behind puts the new screen under the leaving one, so a screen drilled out of shrinks away on top.
    private void AddPage(ScreenTransitionPage page, bool onTop)
    {
        pages.Insert(onTop ? pages.Count : 0, page);
        AddVisualChild(page);
        AddLogicalChild(page);
        InvalidateMeasure();
    }

    private void RemovePage(ScreenTransitionPage page)
    {
        pages.Remove(page);
        RemoveVisualChild(page);
        RemoveLogicalChild(page);
        page.Content = null;
        InvalidateMeasure();
    }

    private bool IsOfType(object? content, Type? type)
    {
        return content is not null && type is not null && type.IsInstanceOfType(content);
    }
}
