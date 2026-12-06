using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace cDiskChart.Controls;

/// <summary>Holds one state of a StateMorph and applies that state's share of the blend.</summary>
internal sealed class StateMorphHost : Decorator
{
    // The outgoing state is gone before the incoming one is half in, so the two never read as one muddled layer.
    private const double FadeShare = 0.6;

    // A state shrinks slightly as it leaves, so the incoming one appears to grow into place.
    private const double HiddenScale = 0.92;
    private const double FullPresence = 1.0;
    private const double CentreOrigin = 0.5;

    private readonly ScaleTransform scale = new();
    private bool isActive;

    public StateMorphHost()
    {
        RenderTransform = scale;
        RenderTransformOrigin = new Point(CentreOrigin, CentreOrigin);
    }

    /// <summary>The state being morphed to; only it takes input and shows in automation.</summary>
    public bool IsActive => isActive;

    /// <summary>Presence runs from 0 (gone) to 1 (fully shown); a settled inactive state collapses out of layout, focus and hit testing.</summary>
    public void Present(double presence, bool active)
    {
        Visibility = presence > 0 || active ? Visibility.Visible : Visibility.Collapsed;
        IsHitTestVisible = active;
        Opacity = Math.Clamp((presence - (FullPresence - FadeShare)) / FadeShare, 0, FullPresence);
        scale.ScaleX = HiddenScale + ((FullPresence - HiddenScale) * presence);
        scale.ScaleY = scale.ScaleX;
        if (isActive == active)
        {
            return;
        }

        isActive = active;
        UIElementAutomationPeer.FromElement(this)?.InvalidatePeer();
    }

    /// <summary>A state larger than the morph overhangs it on the side its content is aligned away from, so aligned edges stay put.</summary>
    public Rect SlotWithin(Size finalSize)
    {
        var width = Math.Max(finalSize.Width, DesiredSize.Width);
        var height = Math.Max(finalSize.Height, DesiredSize.Height);
        var content = Child as FrameworkElement;
        var x = AlignOverhang(finalSize.Width - width, content?.HorizontalAlignment == HorizontalAlignment.Right, content?.HorizontalAlignment == HorizontalAlignment.Center);
        var y = AlignOverhang(finalSize.Height - height, content?.VerticalAlignment == VerticalAlignment.Bottom, content?.VerticalAlignment == VerticalAlignment.Center);
        return new Rect(x, y, width, height);
    }

    /// <summary>Focuses the first tab stop in this state that can take focus, if there is one.</summary>
    public void FocusFirst()
    {
        FocusFirstWithin(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new StateMorphHostAutomationPeer(this);
    }

    private static double AlignOverhang(double overhang, bool isEnd, bool isCentre)
    {
        if (isEnd)
        {
            return overhang;
        }

        return isCentre ? overhang / 2 : 0;
    }

    private static bool FocusFirstWithin(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is UIElement { Focusable: true } element && KeyboardNavigation.GetIsTabStop(element) && element.Focus())
            {
                return true;
            }

            if (FocusFirstWithin(child))
            {
                return true;
            }
        }

        return false;
    }
}
