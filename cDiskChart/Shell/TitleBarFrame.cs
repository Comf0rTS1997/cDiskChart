using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace cDiskChart.Shell;

/// <summary>Frame metrics that content drawn under the caption needs and only the live window can report.</summary>
public static class TitleBarFrame
{
    public static readonly DependencyProperty IsMeasuredProperty = DependencyProperty.RegisterAttached(
        "IsMeasured",
        typeof(bool),
        typeof(TitleBarFrame),
        new PropertyMetadata(false, OnIsMeasuredChanged));

    private static readonly DependencyPropertyKey captionButtonsWidthPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "CaptionButtonsWidth",
        typeof(double),
        typeof(TitleBarFrame),
        new PropertyMetadata(0.0));

    private static readonly DependencyPropertyKey contentMarginPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "ContentMargin",
        typeof(Thickness),
        typeof(TitleBarFrame),
        new PropertyMetadata(default(Thickness)));

    /// <summary>How much of the content's right edge DWM's caption buttons cover.</summary>
    public static readonly DependencyProperty CaptionButtonsWidthProperty = captionButtonsWidthPropertyKey.DependencyProperty;

    /// <summary>Keeps content inside the monitor while maximized, where the off-screen frame is client area.</summary>
    public static readonly DependencyProperty ContentMarginProperty = contentMarginPropertyKey.DependencyProperty;

    public static bool GetIsMeasured(Window window)
    {
        return (bool)window.GetValue(IsMeasuredProperty);
    }

    public static void SetIsMeasured(Window window, bool value)
    {
        window.SetValue(IsMeasuredProperty, value);
    }

    public static double GetCaptionButtonsWidth(Window window)
    {
        return (double)window.GetValue(CaptionButtonsWidthProperty);
    }

    public static Thickness GetContentMargin(Window window)
    {
        return (Thickness)window.GetValue(ContentMarginProperty);
    }

    private static void OnIsMeasuredChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not Window window)
        {
            throw new InvalidOperationException($"{nameof(TitleBarFrame)} can only measure a {nameof(Window)}.");
        }

        if ((bool)e.NewValue)
        {
            // DWM may not place the caption buttons before the first frame, so the first render measures too.
            window.ContentRendered += OnWindowChanged;
            window.StateChanged += OnWindowChanged;
            window.SizeChanged += OnSizeChanged;
            return;
        }

        window.ContentRendered -= OnWindowChanged;
        window.StateChanged -= OnWindowChanged;
        window.SizeChanged -= OnSizeChanged;
        window.ClearValue(captionButtonsWidthPropertyKey);
        window.ClearValue(contentMarginPropertyKey);
    }

    private static void OnWindowChanged(object? sender, EventArgs e)
    {
        Measure((Window)sender!);
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Measure((Window)sender);
    }

    private static void Measure(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(window);
        var margin = window.WindowState == WindowState.Maximized ? MeasureOverhang(handle, dpi) : default;
        window.SetValue(contentMarginPropertyKey, margin);
        window.SetValue(captionButtonsWidthPropertyKey, MeasureCaptionButtons(window, handle, dpi, margin));
    }

    // Measured against the monitor rather than predicted from system metrics, which WPF only reports in part.
    private static Thickness MeasureOverhang(IntPtr handle, DpiScale dpi)
    {
        var bounds = TitleBarNativeMethods.GetWindowBounds(handle);
        var work = TitleBarNativeMethods.GetWorkArea(handle);
        return new Thickness(
            Math.Max(0, work.Left - bounds.Left) / dpi.DpiScaleX,
            Math.Max(0, work.Top - bounds.Top) / dpi.DpiScaleY,
            Math.Max(0, bounds.Right - work.Right) / dpi.DpiScaleX,
            Math.Max(0, bounds.Bottom - work.Bottom) / dpi.DpiScaleY);
    }

    // Uses the new margin instead of the content's layout, which has not caught up with it yet.
    private static double MeasureCaptionButtons(Window window, IntPtr handle, DpiScale dpi, Thickness margin)
    {
        var buttons = TitleBarNativeMethods.GetCaptionButtonBounds(handle);
        if (buttons.Right <= buttons.Left)
        {
            return 0;
        }

        var bounds = TitleBarNativeMethods.GetWindowBounds(handle);
        var client = TitleBarNativeMethods.GetClientBounds(handle);
        var buttonsLeft = window.PointFromScreen(new Point(bounds.Left + buttons.Left, bounds.Top + buttons.Top)).X;
        var contentRight = (client.Right / dpi.DpiScaleX) - margin.Right;
        return Math.Max(0, contentRight - buttonsLeft);
    }
}
