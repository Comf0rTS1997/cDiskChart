using System.Windows;

namespace cDiskChart.Controls;

public sealed partial class ScreenTransitionHost
{
    private const double Hidden = 0.0;
    private const double Settled = 1.0;
    private const double CentreOrigin = 0.5;

    // A drilled-into screen grows from this scale, and shrinks back to it when drilled out of.
    private const double DrillScale = 0.96;

    // The leaving screen is gone by this share of a drill, so the two screens never muddle together.
    private const double LeavingShare = 0.5;

    // A reveal runs two eased steps: the leaving screen's overlays clear by the first, the new screen is in by the second.
    private const double RevealCleared = 1.0;
    private const double RevealArrived = 2.0;

    private static readonly double[] drillSteps = { Settled };
    private static readonly double[] revealSteps = { RevealCleared, RevealArrived };

    private static readonly DependencyProperty progressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(ScreenTransitionHost), new FrameworkPropertyMetadata(Hidden, OnProgressChanged));

    private ScreenTransitionKind kind = ScreenTransitionKind.Instant;
    private ScreenTransitionPage? leaving;
    private int generation;

    private double Progress => (double)GetValue(progressProperty);

    private static void OnProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ScreenTransitionHost)d).Apply();
    }

    private void Switch(object? from, object? to)
    {
        var next = Classify(from, to);
        if (next == ScreenTransitionKind.Instant || !IsLoaded || !FluentMotion.IsEnabled)
        {
            Finish();
            current.Content = to;
            return;
        }

        Begin(next, to);
    }

    private ScreenTransitionKind Classify(object? from, object? to)
    {
        var fromDrill = IsOfType(from, DrillContentType);
        var toDrill = IsOfType(to, DrillContentType);
        if (toDrill && !fromDrill)
        {
            return ScreenTransitionKind.DrillIn;
        }

        if (!fromDrill || toDrill)
        {
            return ScreenTransitionKind.Instant;
        }

        return IsOfType(to, RevealContentType) ? ScreenTransitionKind.Reveal : ScreenTransitionKind.DrillOut;
    }

    // An interrupted transition hands over its current look, so a quick second switch starts where the first stood.
    private void Begin(ScreenTransitionKind next, object? content)
    {
        StopMotion();
        DropLeaving();
        leaving = current;
        leaving.BeginLeaving();
        kind = next;
        current = new ScreenTransitionPage();
        if (next == ScreenTransitionKind.Reveal)
        {
            current.SetValue(arrivesSettledPropertyKey, true);
        }

        current.Content = content;
        AddPage(current, next != ScreenTransitionKind.DrillOut);
        SetValue(progressProperty, Hidden);
        Apply();
        var animation = FluentMotion.Ease(next == ScreenTransitionKind.Reveal ? revealSteps : drillSteps, FluentMotion.NormalDuration);
        var started = ++generation;
        animation.Completed += (_, _) => OnMotionCompleted(started);
        BeginAnimation(progressProperty, animation);
    }

    private void OnMotionCompleted(int started)
    {
        if (started != generation)
        {
            return;
        }

        Finish();
    }

    private void Finish()
    {
        StopMotion();
        DropLeaving();
        kind = ScreenTransitionKind.Instant;
        current.ClearValue(arrivesSettledPropertyKey);
        current.Present(Settled, Settled);
    }

    private void StopMotion()
    {
        generation++;
        BeginAnimation(progressProperty, null);
    }

    private void DropLeaving()
    {
        if (leaving is null)
        {
            return;
        }

        RemovePage(leaving);
        leaving = null;
    }

    private void Apply()
    {
        if (leaving is not { } outgoing)
        {
            return;
        }

        var progress = Progress;
        switch (kind)
        {
            case ScreenTransitionKind.DrillIn:
                current.Present(progress, DrillScale + ((Settled - DrillScale) * progress));
                outgoing.Present(FadeOut(outgoing, progress), outgoing.StartScale);
                break;
            case ScreenTransitionKind.DrillOut:
                current.Present(progress, Settled);
                outgoing.Present(FadeOut(outgoing, progress), outgoing.StartScale + ((DrillScale - outgoing.StartScale) * progress));
                break;
            case ScreenTransitionKind.Reveal:
                var arrival = Math.Clamp(progress - RevealCleared, Hidden, Settled);
                outgoing.SetValue(revealProgressPropertyKey, Math.Min(progress, RevealCleared));
                outgoing.Present(outgoing.StartOpacity * (Settled - arrival), outgoing.StartScale);
                current.Present(arrival, Settled);
                break;
        }
    }

    private static double FadeOut(ScreenTransitionPage outgoing, double progress)
    {
        return outgoing.StartOpacity * (Settled - Math.Min(Settled, progress / LeavingShare));
    }
}
