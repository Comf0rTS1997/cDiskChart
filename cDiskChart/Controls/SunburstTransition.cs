using System.Windows.Media.Animation;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Animates Root changes so the user keeps their place in the tree.</summary>
internal sealed class SunburstTransition
{
    public const double DurationMilliseconds = 250.0;

    // The incoming scene reaches full opacity halfway so shared arcs never look washed out.
    private const double IncomingFadeRate = 2.0;

    private const double FullOpacity = 1.0;

    private const double MinZoomSweep = 1e-6;

    private static readonly IEasingFunction easing = CreateEasing();

    private readonly double outgoingStartOpacity;

    private readonly bool sharesView;

    private readonly double lingeringStartOpacity;

    private SunburstTransition(SunburstTrack? outgoing, SunburstTrack incoming, double outgoingStartOpacity, bool sharesView, SunburstTrack? lingering, double lingeringStartOpacity)
    {
        Outgoing = outgoing;
        Incoming = incoming;
        this.outgoingStartOpacity = outgoingStartOpacity;
        this.sharesView = sharesView;
        Lingering = lingering;
        this.lingeringStartOpacity = lingeringStartOpacity;
    }

    public SunburstTrack? Outgoing { get; }

    public SunburstTrack Incoming { get; }

    /// <summary>The fainter scene of a redirected transition fades out in place so the redirect never pops.</summary>
    public SunburstTrack? Lingering { get; }

    public static SunburstTransition Create(SunburstScene? previous, SunburstScene next)
    {
        if (previous is null)
        {
            return Unfold(null, next);
        }

        FileNode oldRoot = previous.Layout.Root;
        FileNode newRoot = next.Layout.Root;
        if (ReferenceEquals(oldRoot, newRoot))
        {
            return Separate(
                new SunburstTrack(previous, SunburstFrame.Identity, SunburstViewport.Full, SunburstViewport.Full),
                new SunburstTrack(next, SunburstFrame.Identity, SunburstViewport.Full, SunburstViewport.Full));
        }

        if (SunburstLayout.FindSpan(oldRoot, newRoot) is { } inward && inward.SweepAngle > MinZoomSweep)
        {
            SunburstViewport focus = SunburstViewport.Focus(inward);
            return Shared(
                new SunburstTrack(previous, SunburstFrame.Identity, SunburstViewport.Full, focus),
                new SunburstTrack(next, SunburstFrame.FromSpan(inward), SunburstViewport.Full, focus));
        }

        if (SunburstLayout.FindSpan(newRoot, oldRoot) is { } outward && outward.SweepAngle > MinZoomSweep)
        {
            SunburstViewport focus = SunburstViewport.Focus(outward);
            return Shared(
                new SunburstTrack(previous, SunburstFrame.FromSpan(outward), focus, SunburstViewport.Full),
                new SunburstTrack(next, SunburstFrame.Identity, focus, SunburstViewport.Full));
        }

        return Unfold(previous, next);
    }

    public static double Ease(double progress)
    {
        return easing.Ease(Math.Clamp(progress, 0.0, FullOpacity));
    }

    /// <summary>Continues from the more visible scene so a quick second click never blinks.</summary>
    public SunburstTransition Redirect(SunburstScene next, double eased)
    {
        SunburstTrack drawn = Incoming;
        double opacity = IncomingOpacity(eased);
        SunburstTrack? fainter = Outgoing;
        double fainterOpacity = Outgoing is null ? 0.0 : OutgoingOpacity(eased);
        if (Outgoing is not null && fainterOpacity > opacity)
        {
            (drawn, fainter) = (Outgoing, Incoming);
            (opacity, fainterOpacity) = (fainterOpacity, opacity);
        }

        SunburstTransition continued = Create(drawn.Scene, next).ContinueFrom(drawn.Frame, drawn.ViewAt(eased), opacity);
        if (fainter is null)
        {
            return continued;
        }

        SunburstViewport frozen = fainter.ViewAt(eased);
        SunburstTrack lingering = fainter with { Start = frozen, End = frozen };
        return new SunburstTransition(continued.Outgoing, continued.Incoming, continued.outgoingStartOpacity, continued.sharesView, lingering, fainterOpacity);
    }

    /// <summary>Starts from the on-screen frame so an interrupted animation never jumps.</summary>
    public SunburstTransition ContinueFrom(SunburstFrame drawnFrame, SunburstViewport drawnView, double drawnOpacity)
    {
        if (Outgoing is null)
        {
            return this;
        }

        SunburstViewport start = drawnView.Rebase(drawnFrame, Outgoing.Frame);
        SunburstTrack outgoing = Outgoing with { Start = start };
        SunburstTrack incoming = sharesView ? Incoming with { Start = start } : Incoming;
        return new SunburstTransition(outgoing, incoming, drawnOpacity, sharesView, Lingering, lingeringStartOpacity);
    }

    public double IncomingOpacity(double eased)
    {
        return Math.Min(FullOpacity, eased * IncomingFadeRate);
    }

    public double OutgoingOpacity(double eased)
    {
        return outgoingStartOpacity * (FullOpacity - eased);
    }

    public double LingeringOpacity(double eased)
    {
        return lingeringStartOpacity * (FullOpacity - eased);
    }

    private static IEasingFunction CreateEasing()
    {
        var cubic = new CubicEase();
        cubic.EasingMode = EasingMode.EaseInOut;
        cubic.Freeze();
        return cubic;
    }

    // Zoom transitions move both scenes through one camera so related arcs stay aligned.
    private static SunburstTransition Shared(SunburstTrack outgoing, SunburstTrack incoming)
    {
        return new SunburstTransition(outgoing, incoming, FullOpacity, true, null, 0.0);
    }

    private static SunburstTransition Separate(SunburstTrack? outgoing, SunburstTrack incoming)
    {
        return new SunburstTransition(outgoing, incoming, FullOpacity, false, null, 0.0);
    }

    private static SunburstTransition Unfold(SunburstScene? previous, SunburstScene next)
    {
        SunburstTrack? outgoing = previous is null
            ? null
            : new SunburstTrack(previous, SunburstFrame.Identity, SunburstViewport.Full, SunburstViewport.Full);
        return Separate(outgoing, new SunburstTrack(next, SunburstFrame.Identity, SunburstViewport.Collapsed, SunburstViewport.Full));
    }
}
