using cDiskChart.Controls;

namespace cDiskChart.Tests;

public sealed class SunburstLabelFitTests
{
    private const int Precision = 6;
    private const double TitleFont = 14.0;
    private const double SizeFont = 22.4;
    private const double ShareFont = 11.9;
    private const double TitleHeight = 18.6;
    private const double SizeHeight = 29.8;
    private const double ShareHeight = 15.8;
    private const double LargeDisc = 57.6;
    private const double MediumDisc = 36.6;
    private const double TinyDisc = 17.1;
    private const double TooSmallDisc = 8.0;
    private const double SweepStart = 4.0;
    private const double SweepEnd = 120.0;
    private const double SweepStep = 0.5;

    private static readonly SunburstLabelLine shortTitle = new(34.0, TitleHeight, TitleFont);
    private static readonly SunburstLabelLine mediumTitle = new(60.0, TitleHeight, TitleFont);
    private static readonly SunburstLabelLine longTitle = new(230.0, TitleHeight, TitleFont);
    private static readonly SunburstLabelLine wideSize = new(70.0, SizeHeight, SizeFont);
    private static readonly SunburstLabelLine narrowSize = new(60.0, SizeHeight, SizeFont);
    private static readonly SunburstLabelLine share = new(30.0, ShareHeight, ShareFont);

    [Fact]
    public void Fit_WithRoomToSpare_KeepsPreferredFontsAndStacksLinesAroundTheCentre()
    {
        var plan = SunburstLabelFit.Fit(LargeDisc, shortTitle, wideSize, share)!;

        Assert.Equal(TitleFont, plan.Title!.Value.FontSize);
        Assert.Equal(SizeFont, plan.Size.FontSize);
        Assert.Equal(ShareFont, plan.Share!.Value.FontSize);
        Assert.Equal(-(TitleHeight + SizeHeight + ShareHeight) / 2.0, plan.Title.Value.Top, Precision);
        Assert.Equal(plan.Title.Value.Top + TitleHeight, plan.Size.Top, Precision);
        Assert.Equal(plan.Size.Top + SizeHeight, plan.Share.Value.Top, Precision);
        Assert.InRange(plan.Size.Width, wideSize.Width, LargeDisc * SunburstLabelFit.MaxWidthRatio);
    }

    [Fact]
    public void Fit_LongNameWithRoomToSpare_KeepsItsFontAndIsLeftToEllipsize()
    {
        var plan = SunburstLabelFit.Fit(LargeDisc, longTitle, wideSize, null)!;
        var title = plan.Title!.Value;

        Assert.Equal(TitleFont, title.FontSize);
        Assert.InRange(title.Width, SunburstLabelFit.MinTitleEms * TitleFont, longTitle.Width);
    }

    [Fact]
    public void Fit_SmallerDisc_ShrinksTheSizeFirstAndLeavesAFittingNameAlone()
    {
        var plan = SunburstLabelFit.Fit(MediumDisc, shortTitle, wideSize, null)!;

        Assert.InRange(plan.Size.FontSize, SunburstLabelFit.MinFontSize, SizeFont);
        Assert.True(plan.Size.FontSize < SizeFont);
        Assert.True(SunburstLabelFit.FitsWhole(wideSize, plan.Size));
        Assert.Equal(TitleFont, plan.Title!.Value.FontSize);
    }

    [Fact]
    public void Fit_NameThatCanShowWholeAboveTheMinimum_ShrinksToFitWhole()
    {
        var plan = SunburstLabelFit.Fit(MediumDisc, mediumTitle, wideSize, null)!;
        var title = plan.Title!.Value;

        Assert.InRange(title.FontSize, SunburstLabelFit.MinFontSize, TitleFont);
        Assert.True(title.FontSize < TitleFont);
        Assert.True(SunburstLabelFit.FitsWhole(mediumTitle, title));
        Assert.True(SunburstLabelFit.FitsWhole(wideSize, plan.Size));
    }

    [Fact]
    public void Fit_TinyDisc_DropsShareAndNameBeforeCuttingTheSize()
    {
        var plan = SunburstLabelFit.Fit(TinyDisc, shortTitle, narrowSize, share)!;

        Assert.Null(plan.Title);
        Assert.Null(plan.Share);
        Assert.True(SunburstLabelFit.FitsWhole(narrowSize, plan.Size));
        Assert.Equal(-narrowSize.HeightAt(plan.Size.FontSize) / 2.0, plan.Size.Top, Precision);
    }

    [Fact]
    public void Fit_DiscTooSmallForTheSizeAtTheMinimumFont_ShowsNoLabel()
    {
        Assert.Null(SunburstLabelFit.Fit(TooSmallDisc, shortTitle, wideSize, share));
        Assert.Null(SunburstLabelFit.Fit(0.0, shortTitle, wideSize, share));
    }

    [Fact]
    public void Fit_AnyDisc_NeverCutsTheSizeNorLeavesTheDisc()
    {
        for (var radius = SweepStart; radius <= SweepEnd; radius += SweepStep)
        {
            var plan = SunburstLabelFit.Fit(radius, longTitle, wideSize, share);
            if (plan is null)
            {
                continue;
            }

            Assert.True(SunburstLabelFit.FitsWhole(wideSize, plan.Size));
            Assert.InRange(plan.Size.FontSize, SunburstLabelFit.MinFontSize, SizeFont);
            AssertInsideDisc(radius, plan.Size, wideSize);
            Assert.True(plan.Share is null || plan.Title is not null);
            if (plan.Title is { } title)
            {
                Assert.InRange(title.FontSize, SunburstLabelFit.MinFontSize, TitleFont);
                Assert.True(title.Width >= SunburstLabelFit.MinTitleEms * title.FontSize);
                AssertInsideDisc(radius, title, longTitle);
            }

            if (plan.Share is { } shareSlot)
            {
                Assert.True(SunburstLabelFit.FitsWhole(share, shareSlot));
                AssertInsideDisc(radius, shareSlot, share);
            }
        }
    }

    private static void AssertInsideDisc(double radius, SunburstLabelSlot slot, SunburstLabelLine line)
    {
        var usable = radius * SunburstLabelFit.UsableRadiusRatio;
        Assert.InRange(slot.Top, -usable, usable);
        Assert.InRange(slot.Top + line.HeightAt(slot.FontSize), -usable, usable);
    }
}
