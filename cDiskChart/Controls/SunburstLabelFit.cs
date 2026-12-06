namespace cDiskChart.Controls;

/// <summary>Measured once at its preferred size, then scaled linearly so fitting never re-measures text.</summary>
internal readonly record struct SunburstLabelLine(double Width, double Height, double FontSize)
{
    public double WidthAt(double fontSize)
    {
        return Width * fontSize / FontSize;
    }

    public double HeightAt(double fontSize)
    {
        return Height * fontSize / FontSize;
    }
}

/// <summary>Top is relative to the disc centre so the plan stays independent of where the wheel is drawn.</summary>
internal readonly record struct SunburstLabelSlot(double FontSize, double Top, double Width);

/// <summary>Title and Share are optional so the size can always be shown whole.</summary>
internal sealed record SunburstLabelPlan(SunburstLabelSlot? Title, SunburstLabelSlot Size, SunburstLabelSlot? Share);

/// <summary>Kept pure so the centre label's fitting rules can be unit-tested without rendering.</summary>
internal static class SunburstLabelFit
{
    public const double MinFontSize = 8.0;

    // Same box as the original fixed label, so wheels with room to spare look unchanged.
    public const double MaxWidthRatio = 1.6;

    // Keeps glyphs off the rim of the disc.
    public const double UsableRadiusRatio = 0.92;

    // Glyph advances round per font size, so the linear width estimate gets a little slack.
    public const double WidthSlack = 0.97;

    // A name with less room than this would show little more than an ellipsis.
    public const double MinTitleEms = 3.0;

    private const double ShrinkStep = 0.95;

    private const int MaxPasses = 64;

    public static SunburstLabelPlan? Fit(double discRadius, SunburstLabelLine title, SunburstLabelLine size, SunburstLabelLine? share)
    {
        if (discRadius <= 0.0)
        {
            return null;
        }

        // The least important line goes first, so the size is never the one that gets cut.
        return TryFit(discRadius, title, size, share)
            ?? TryFit(discRadius, title, size, null)
            ?? TryFit(discRadius, null, size, null);
    }

    public static bool FitsWhole(SunburstLabelLine line, SunburstLabelSlot slot)
    {
        return line.WidthAt(slot.FontSize) <= slot.Width * WidthSlack;
    }

    private static SunburstLabelPlan? TryFit(double discRadius, SunburstLabelLine? title, SunburstLabelLine size, SunburstLabelLine? share)
    {
        SunburstLabelPlan plan = Stack(discRadius, title, size, share, Preferred(title, size, share));
        for (int pass = 0; pass < MaxPasses; pass++)
        {
            SunburstLabelPlan? smaller = ShrinkOneLine(discRadius, title, size, share, plan);
            if (smaller is null)
            {
                break;
            }

            plan = smaller;
        }

        return IsAcceptable(title, size, share, plan) ? plan : null;
    }

    // One small step at a time in priority order, so the size shrinks before the name and nothing overshoots.
    private static SunburstLabelPlan? ShrinkOneLine(double discRadius, SunburstLabelLine? title, SunburstLabelLine size, SunburstLabelLine? share, SunburstLabelPlan plan)
    {
        (double titleFont, double sizeFont, double shareFont) = Fonts(plan);
        if (!FitsWhole(size, plan.Size) && sizeFont > MinFontSize)
        {
            return Stack(discRadius, title, size, share, (titleFont, Shrink(sizeFont), shareFont));
        }

        if (title is { } titleLine && plan.Title is { } titleSlot && TitleWantsSmaller(titleLine, titleSlot))
        {
            return Stack(discRadius, title, size, share, (Shrink(titleFont), sizeFont, shareFont));
        }

        if (share is { } shareLine && plan.Share is { } shareSlot && !FitsWhole(shareLine, shareSlot) && shareFont > MinFontSize)
        {
            return Stack(discRadius, title, size, share, (titleFont, sizeFont, Shrink(shareFont)));
        }

        return null;
    }

    // A name shrinks only to show whole or to get minimal room; otherwise it keeps its size and ellipsizes.
    private static bool TitleWantsSmaller(SunburstLabelLine title, SunburstLabelSlot slot)
    {
        if (slot.FontSize <= MinFontSize || FitsWhole(title, slot))
        {
            return false;
        }

        double room = slot.Width * WidthSlack;
        bool canShowWhole = slot.FontSize * room / title.WidthAt(slot.FontSize) >= MinFontSize;
        return canShowWhole || slot.Width < MinTitleEms * slot.FontSize;
    }

    private static bool IsAcceptable(SunburstLabelLine? title, SunburstLabelLine size, SunburstLabelLine? share, SunburstLabelPlan plan)
    {
        if (!FitsWhole(size, plan.Size))
        {
            return false;
        }

        if (share is { } shareLine && (plan.Share is not { } shareSlot || !FitsWhole(shareLine, shareSlot)))
        {
            return false;
        }

        return title is null || (plan.Title is { } titleSlot && titleSlot.Width >= MinTitleEms * titleSlot.FontSize);
    }

    private static SunburstLabelPlan Stack(double discRadius, SunburstLabelLine? title, SunburstLabelLine size, SunburstLabelLine? share, (double Title, double Size, double Share) fonts)
    {
        double titleHeight = title?.HeightAt(fonts.Title) ?? 0.0;
        double sizeHeight = size.HeightAt(fonts.Size);
        double shareHeight = share?.HeightAt(fonts.Share) ?? 0.0;
        double top = -(titleHeight + sizeHeight + shareHeight) / 2.0;
        SunburstLabelSlot? titleSlot = title is null ? null : CreateSlot(discRadius, fonts.Title, top, titleHeight);
        top += titleHeight;
        SunburstLabelSlot sizeSlot = CreateSlot(discRadius, fonts.Size, top, sizeHeight);
        top += sizeHeight;
        SunburstLabelSlot? shareSlot = share is null ? null : CreateSlot(discRadius, fonts.Share, top, shareHeight);
        return new SunburstLabelPlan(titleSlot, sizeSlot, shareSlot);
    }

    // A line may use the disc's chord at its edge farthest from the centre, capped at the original label width.
    private static SunburstLabelSlot CreateSlot(double discRadius, double fontSize, double top, double height)
    {
        double usable = discRadius * UsableRadiusRatio;
        double farthest = Math.Max(Math.Abs(top), Math.Abs(top + height));
        double chord = farthest >= usable ? 0.0 : 2.0 * Math.Sqrt((usable * usable) - (farthest * farthest));
        return new SunburstLabelSlot(fontSize, top, Math.Min(discRadius * MaxWidthRatio, chord));
    }

    private static (double Title, double Size, double Share) Preferred(SunburstLabelLine? title, SunburstLabelLine size, SunburstLabelLine? share)
    {
        return (title?.FontSize ?? 0.0, size.FontSize, share?.FontSize ?? 0.0);
    }

    private static (double Title, double Size, double Share) Fonts(SunburstLabelPlan plan)
    {
        return (plan.Title?.FontSize ?? 0.0, plan.Size.FontSize, plan.Share?.FontSize ?? 0.0);
    }

    private static double Shrink(double fontSize)
    {
        return Math.Max(MinFontSize, fontSize * ShrinkStep);
    }
}
