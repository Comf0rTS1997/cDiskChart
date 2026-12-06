using System.Collections;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>Live scan text drawn from cached glyphs, because every changed TextBlock reopens and maps its font file on the UI thread.</summary>
public sealed class ScanningGlyphText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ScanningGlyphText), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>A TextBlock style, so live values stay on the same type ramp as the labels around them.</summary>
    public static readonly DependencyProperty TextStyleProperty = DependencyProperty.Register(
        nameof(TextStyle), typeof(Style), typeof(ScanningGlyphText), new FrameworkPropertyMetadata(null, OnTextStyleChanged));

    // Mirrors the styled TextBlock's brush so a theme switch repaints; not Foreground itself, which the TextBlock inherits back.
    private static readonly DependencyProperty glyphBrushProperty = DependencyProperty.Register(
        "GlyphBrush", typeof(Brush), typeof(ScanningGlyphText), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    // Resolves the style and lays out only the text the glyphs cannot draw.
    private readonly TextBlock styled = new();
    private GlyphTypeface? glyphTypeface;
    private ScanningGlyphLine? line;

    public ScanningGlyphText()
    {
        AddVisualChild(styled);
        AddLogicalChild(styled);
        SetBinding(glyphBrushProperty, new Binding { Source = styled, Path = new PropertyPath(TextBlock.ForegroundProperty) });
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Style? TextStyle
    {
        get => (Style?)GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty, value);
    }

    protected override int VisualChildrenCount => 1;

    protected override IEnumerator LogicalChildren => new[] { styled }.GetEnumerator();

    protected override Visual GetVisualChild(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
        return styled;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        line = CreateLine(availableSize.Width);

        // Left empty the TextBlock shapes nothing, yet still measures the style's line height.
        styled.Text = line is null ? Text : string.Empty;
        styled.Measure(availableSize);
        return line is null ? styled.DesiredSize : new Size(line.Width, styled.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        styled.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var family = styled.FontFamily;

        // Splits a taller style line height the way the font splits ascent and descent.
        var baseline = styled.DesiredSize.Height * family.Baseline / family.LineSpacing;
        var run = line?.CreateRun(baseline, (float)VisualTreeHelper.GetDpi(this).PixelsPerDip, Language);
        if (run is null)
        {
            return;
        }

        drawingContext.DrawGlyphRun((Brush)GetValue(glyphBrushProperty), run);
    }

    // Glyph runs bake in pixels per dip, so a monitor change redraws them.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new ScanningGlyphTextAutomationPeer(this);
    }

    private static void OnTextStyleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ScanningGlyphText)d;
        control.styled.Style = (Style?)e.NewValue;
        control.glyphTypeface = null;
        control.InvalidateMeasure();
    }

    private ScanningGlyphLine? CreateLine(double maxWidth)
    {
        glyphTypeface ??= ResolveGlyphTypeface();
        if (glyphTypeface is null)
        {
            return null;
        }

        return ScanningGlyphLine.Create(Text, glyphTypeface, styled.FontSize, maxWidth, styled.TextTrimming != TextTrimming.None);
    }

    private GlyphTypeface? ResolveGlyphTypeface()
    {
        var typeface = new Typeface(styled.FontFamily, styled.FontStyle, styled.FontWeight, styled.FontStretch);
        return typeface.TryGetGlyphTypeface(out var resolved) ? resolved : null;
    }
}
