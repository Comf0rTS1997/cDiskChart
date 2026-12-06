using System.Windows;
using cDiskChart.Controls;
using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class SunburstTransitionTests
{
    private const int MaxRings = 5;
    private const int Precision = 6;
    private const double InterruptedProgress = 0.4;
    private const double MostlyOutgoingProgress = 0.15;
    private const double MostlyIncomingProgress = 0.8;
    private const double ViewSide = 400.0;
    private const double TransitionStart = 0.0;
    private const long VideoSize = 400;
    private const long AudioSize = 100;
    private const long TextSize = 200;
    private const long OtherSize = 300;
    private const string MediaPath = "media";
    private const string DeepPath = @"media\deep";

    [Fact]
    public void Create_WithoutPreviousSceneUnfoldsFromCollapsed()
    {
        var transition = SunburstTransition.Create(null, Scene(CreateTree()));

        Assert.Null(transition.Outgoing);
        Assert.Equal(SunburstViewport.Collapsed, transition.Incoming.Start);
        Assert.Equal(SunburstViewport.Full, transition.Incoming.End);
    }

    [Fact]
    public void Create_ForSameRootCrossFadesAtFullView()
    {
        var root = CreateTree();

        var transition = SunburstTransition.Create(Scene(root), Scene(root));

        var outgoing = Assert.IsType<SunburstTrack>(transition.Outgoing);
        Assert.Equal(SunburstViewport.Full, outgoing.Start);
        Assert.Equal(SunburstViewport.Full, outgoing.End);
        Assert.Equal(SunburstViewport.Full, transition.Incoming.Start);
        Assert.Equal(SunburstViewport.Full, transition.Incoming.End);
    }

    [Fact]
    public void Create_ForDescendantRootZoomsIntoItsSpan()
    {
        var root = CreateTree();
        var media = SunburstTestTree.Find(root, MediaPath);
        var span = Assert.NotNull(SunburstLayout.FindSpan(root, media));

        var transition = SunburstTransition.Create(Scene(root), Scene(media));

        Assert.Equal(SunburstViewport.Focus(span), Assert.IsType<SunburstTrack>(transition.Outgoing).End);
        Assert.Equal(SunburstFrame.FromSpan(span), transition.Incoming.Frame);
    }

    [Fact]
    public void Create_ForAncestorRootZoomsOutFromTheOldSpan()
    {
        var root = CreateTree();
        var media = SunburstTestTree.Find(root, MediaPath);
        var span = Assert.NotNull(SunburstLayout.FindSpan(root, media));

        var transition = SunburstTransition.Create(Scene(media), Scene(root));

        Assert.Equal(SunburstViewport.Focus(span), Assert.IsType<SunburstTrack>(transition.Outgoing).Start);
        Assert.Equal(SunburstViewport.Full, transition.Incoming.End);
    }

    [Fact]
    public void Create_ForUnrelatedRootUnfoldsFromCollapsed()
    {
        var transition = SunburstTransition.Create(Scene(CreateTree()), Scene(CreateTree()));

        Assert.Equal(SunburstViewport.Collapsed, transition.Incoming.Start);
    }

    [Theory]
    [InlineData(DeepPath)]
    [InlineData("")]
    [InlineData(null)]
    public void ContinueFrom_StartsOutgoingSceneExactlyWhereTheInterruptedOneWasDrawn(string? nextRootPath)
    {
        var root = CreateTree();
        var mediaScene = Scene(SunburstTestTree.Find(root, MediaPath));
        var interrupted = SunburstTransition.Create(Scene(root), mediaScene);
        var eased = SunburstTransition.Ease(InterruptedProgress);
        var drawnFrame = interrupted.Incoming.Frame;
        var drawnView = interrupted.Incoming.ViewAt(eased);
        var drawnOpacity = interrupted.IncomingOpacity(eased);

        var resumed = SunburstTransition.Create(mediaScene, Scene(ResolveNextRoot(root, nextRootPath))).ContinueFrom(drawnFrame, drawnView, drawnOpacity);

        var outgoing = Assert.IsType<SunburstTrack>(resumed.Outgoing);
        Assert.Same(mediaScene, outgoing.Scene);
        Assert.Equal(drawnOpacity, resumed.OutgoingOpacity(TransitionStart), Precision);
        AssertSameProjection(mediaScene, drawnFrame, drawnView, outgoing);
    }

    [Theory]
    [InlineData(MostlyOutgoingProgress, true)]
    [InlineData(MostlyIncomingProgress, false)]
    public void Redirect_ContinuesFromWhicheverSceneIsMoreOpaque(double progress, bool continuesFromOutgoing)
    {
        var root = CreateTree();
        var deepScene = Scene(SunburstTestTree.Find(root, DeepPath));
        var mediaScene = Scene(SunburstTestTree.Find(root, MediaPath));
        var interrupted = SunburstTransition.Create(deepScene, mediaScene);
        var eased = SunburstTransition.Ease(progress);
        var chosen = continuesFromOutgoing ? Assert.IsType<SunburstTrack>(interrupted.Outgoing) : interrupted.Incoming;
        var chosenOpacity = continuesFromOutgoing ? interrupted.OutgoingOpacity(eased) : interrupted.IncomingOpacity(eased);

        var redirected = interrupted.Redirect(Scene(root), eased);

        var outgoing = Assert.IsType<SunburstTrack>(redirected.Outgoing);
        Assert.Same(continuesFromOutgoing ? deepScene : mediaScene, outgoing.Scene);
        Assert.Equal(chosenOpacity, redirected.OutgoingOpacity(TransitionStart), Precision);
        AssertSameProjection(chosen.Scene, chosen.Frame, chosen.ViewAt(eased), outgoing);
    }

    private static void AssertSameProjection(SunburstScene scene, SunburstFrame drawnFrame, SunburstViewport drawnView, SunburstTrack continuing)
    {
        var radii = SunburstRadii.FromSize(new Size(ViewSide, ViewSide), MaxRings);
        foreach (var arc in scene.Layout.Arcs)
        {
            var wasDrawn = SunburstRenderer.TryProject(arc, drawnFrame, drawnView, radii, out var drawn);
            var isDrawn = SunburstRenderer.TryProject(arc, continuing.Frame, continuing.ViewAt(TransitionStart), radii, out var continued);
            Assert.Equal(wasDrawn, isDrawn);
            Assert.Equal(drawn.InnerRadius, continued.InnerRadius, Precision);
            Assert.Equal(drawn.OuterRadius, continued.OuterRadius, Precision);
            Assert.Equal(drawn.StartAngle, continued.StartAngle, Precision);
            Assert.Equal(drawn.SweepAngle, continued.SweepAngle, Precision);
        }
    }

    /// <summary>A path below root zooms in, empty zooms back out to root, null jumps to an unrelated tree.</summary>
    private static FileNode ResolveNextRoot(FileNode root, string? nextRootPath)
    {
        if (nextRootPath is null)
        {
            return CreateTree();
        }

        return nextRootPath.Length == 0 ? root : SunburstTestTree.Find(root, nextRootPath);
    }

    private static SunburstScene Scene(FileNode root)
    {
        return new SunburstScene(SunburstLayout.Build(root, MaxRings));
    }

    /// <summary>X:\t{media{deep{a.mp4, b.mp3}, c.txt}, other.bin}.</summary>
    private static FileNode CreateTree()
    {
        return SunburstTestTree.Root(
            @"X:\t",
            SunburstTestTree.Dir(
                MediaPath,
                SunburstTestTree.Dir("deep", SunburstTestTree.File("a.mp4", VideoSize), SunburstTestTree.File("b.mp3", AudioSize)),
                SunburstTestTree.File("c.txt", TextSize)),
            SunburstTestTree.File("other.bin", OtherSize));
    }
}
