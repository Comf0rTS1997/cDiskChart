using System.Windows;
using System.Windows.Media;
using cDiskChart.Controls;
using cDiskChart.Models;
using cDiskChart.Scanning;

namespace cDiskChart.Tests;

public sealed class SunburstFreeSpaceTests
{
    private const int MaxRings = 5;
    private const int FirstRing = 1;
    private const int Precision = 6;
    private const double ViewSide = 400.0;
    private const double MidTransition = 0.5;
    private const double FreeShare = 0.6;
    private const long VideoSize = 2000;
    private const long DocumentSize = 500;
    private const long LibrarySize = 1000;
    private const long TotalBytes = 10000;
    private const long FreeBytes = 6000;
    private const string UsersPath = "Users";
    private const string VideoName = "clip.mp4";

    [Fact]
    public void Build_KeepsFreeSpaceAtItsShareOfTheDrive()
    {
        var layout = SunburstLayout.Build(CreateDrive(), MaxRings);

        var free = ArcOf(layout, FileCategory.FreeSpace);
        Assert.True(free.IsBlank);
        Assert.Equal(FirstRing, free.Ring);
        Assert.Equal(SunburstLayout.FullCircle * FreeShare, free.SweepAngle, Precision);
        Assert.Single(layout.Arcs, arc => arc.IsBlank);
    }

    [Fact]
    public void HitTest_StillFindsTheBlankFreeSpace()
    {
        var layout = SunburstLayout.Build(CreateDrive(), MaxRings);
        var radii = CreateRadii();
        var free = ArcOf(layout, FileCategory.FreeSpace);
        Assert.True(SunburstRenderer.TryProject(free, radii, out var sector));
        var point = MidPoint(radii.Center, sector);

        var hit = layout.FindArc(radii.RingAt(point), radii.AngleAt(point));

        Assert.Same(free, hit);
    }

    [Theory]
    [MemberData(nameof(StyleCases))]
    public void ApplyStyles_GroupsEveryArcExceptFreeSpace(SunburstColorMode mode, FileCategory? category, string? search)
    {
        var scene = CreateScene(CreateDrive(), CreatePalette(), mode, category, search);

        var grouped = scene.Groups.SelectMany(group => group.ArcIndices).Select(index => scene.Layout.Arcs[index]).ToList();

        Assert.DoesNotContain(grouped, arc => arc.IsBlank);
        Assert.Equal(scene.Layout.Arcs.Count - 1, grouped.Count);
    }

    [Theory]
    [MemberData(nameof(StyleCases))]
    public void DrawScene_PaintsHiddenSpaceButNothingOverFreeSpace(SunburstColorMode mode, FileCategory? category, string? search)
    {
        var palette = CreatePalette();
        var scene = CreateScene(CreateDrive(), palette, mode, category, search);

        Assert.False(IsPaintedOver(scene, palette, SunburstFrame.Identity, SunburstViewport.Full, ArcOf(scene.Layout, FileCategory.FreeSpace)));
        Assert.True(IsPaintedOver(scene, palette, SunburstFrame.Identity, SunburstViewport.Full, ArcOf(scene.Layout, FileCategory.Hidden)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DrawScene_LeavesFreeSpaceEmptyMidTransition(bool zoomsOut)
    {
        var root = CreateDrive();
        var palette = CreatePalette();
        var driveScene = CreateScene(root, palette, SunburstColorMode.Branch, null, null);
        var previous = zoomsOut ? CreateScene(SunburstTestTree.Find(root, UsersPath), palette, SunburstColorMode.Branch, null, null) : null;
        var incoming = SunburstTransition.Create(previous, driveScene).Incoming;
        var view = incoming.ViewAt(SunburstTransition.Ease(MidTransition));
        var users = Assert.IsType<SunburstArc>(driveScene.Layout.FindArc(SunburstTestTree.Find(root, UsersPath)));

        Assert.False(IsPaintedOver(driveScene, palette, incoming.Frame, view, ArcOf(driveScene.Layout, FileCategory.FreeSpace)));
        Assert.True(IsPaintedOver(driveScene, palette, incoming.Frame, view, users));
    }

    [Fact]
    public void CreateOutline_DrawsNoRingAroundFreeSpace()
    {
        var layout = SunburstLayout.Build(CreateDrive(), MaxRings);
        var radii = CreateRadii();

        Assert.True(SunburstRenderer.CreateOutline(layout, [NodeOf(layout, FileCategory.FreeSpace)], radii).IsEmpty());
        Assert.False(SunburstRenderer.CreateOutline(layout, [NodeOf(layout, FileCategory.Hidden)], radii).IsEmpty());
    }

    public static TheoryData<SunburstColorMode, FileCategory?, string?> StyleCases()
    {
        return new TheoryData<SunburstColorMode, FileCategory?, string?>
        {
            { SunburstColorMode.Branch, null, null },
            { SunburstColorMode.Category, null, null },
            { SunburstColorMode.Branch, null, VideoName },
            { SunburstColorMode.Category, FileCategory.FreeSpace, null },
            { SunburstColorMode.Branch, FileCategory.Video, null },
        };
    }

    private static bool IsPaintedOver(SunburstScene scene, SunburstPalette palette, SunburstFrame frame, SunburstViewport view, SunburstArc arc)
    {
        var radii = CreateRadii();
        Assert.True(SunburstRenderer.TryProject(arc, frame, view, radii, out var sector));
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            SunburstRenderer.DrawScene(context, scene, frame, view, radii, palette);
        }

        return VisualTreeHelper.HitTest(visual, MidPoint(radii.Center, sector)) is not null;
    }

    private static Point MidPoint(Point center, SunburstSector sector)
    {
        var radius = (sector.InnerRadius + sector.OuterRadius) / 2.0;
        return SunburstGeometry.Polar(center, radius, sector.StartAngle + (sector.SweepAngle / 2.0));
    }

    private static SunburstScene CreateScene(FileNode root, SunburstPalette palette, SunburstColorMode mode, FileCategory? category, string? search)
    {
        var filter = new SunburstFilter(category, search);
        var matches = filter.IsActive ? SunburstMatchIndex.Build(root, filter) : null;
        var scene = new SunburstScene(SunburstLayout.Build(root, MaxRings));
        scene.ApplyStyles(palette, new SunburstStyleContext(filter, matches, mode, new SunburstCategoryCache()));
        return scene;
    }

    private static SunburstPalette CreatePalette()
    {
        return new SunburstPalette(SunburstBrushes.SmallItems, SunburstBrushes.HiddenSpace);
    }

    private static SunburstRadii CreateRadii()
    {
        return SunburstRadii.FromSize(new Size(ViewSide, ViewSide), MaxRings);
    }

    private static SunburstArc ArcOf(SunburstLayout layout, FileCategory synthetic)
    {
        return Assert.Single(layout.GetRing(FirstRing), arc => arc.Node is { IsSynthetic: true } node && node.Category == synthetic);
    }

    private static FileNode NodeOf(SunburstLayout layout, FileCategory synthetic)
    {
        return Assert.IsType<FileNode>(ArcOf(layout, synthetic).Node);
    }

    /// <summary>X:\ with 3500 scanned bytes on a 10000-byte drive: 6000 free and 500 hidden.</summary>
    private static FileNode CreateDrive()
    {
        var root = SunburstTestTree.Root(
            @"X:\",
            SunburstTestTree.Dir(UsersPath, SunburstTestTree.File(VideoName, VideoSize), SunburstTestTree.File("notes.docx", DocumentSize)),
            SunburstTestTree.Dir("Windows", SunburstTestTree.File("core.dll", LibrarySize)));
        return DriveSpaceInfo.AddDriveSynthetics(root, TotalBytes, FreeBytes);
    }
}
