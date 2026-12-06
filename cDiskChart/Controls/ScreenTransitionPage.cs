using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>One screen inside a ScreenTransitionHost, remembering how it looked when it started to leave.</summary>
internal sealed class ScreenTransitionPage : ContentPresenter
{
    private const double Full = 1.0;
    private const double CentreOrigin = 0.5;

    private readonly ScaleTransform scale = new();

    public ScreenTransitionPage()
    {
        RenderTransform = scale;
        RenderTransformOrigin = new Point(CentreOrigin, CentreOrigin);
    }

    public double StartOpacity { get; private set; } = Full;

    public double StartScale { get; private set; } = Full;

    /// <summary>Keeps the page's current look as the starting point, so an interrupted transition carries on without a jump.</summary>
    public void BeginLeaving()
    {
        StartOpacity = Opacity;
        StartScale = scale.ScaleX;
        IsHitTestVisible = false;
    }

    public void Present(double opacity, double scaleFactor)
    {
        Opacity = opacity;
        scale.ScaleX = scaleFactor;
        scale.ScaleY = scaleFactor;
    }
}
