using System.Windows;
using System.Windows.Media;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Frozen so one default instance is safely shared by every control.</summary>
internal static class SunburstBrushes
{
    private const double PatternTileSize = 8.0;

    private const int NeighbourTiles = 1;

    private const double HiddenStripeWidth = 3.0;

    private const double HiddenBaseShade = 0.75;

    private const double HiddenStripeShade = 0.55;

    private static readonly Color centerColor = Color.FromArgb(0x26, 0x80, 0x80, 0x80);

    private static readonly Color labelColor = Color.FromRgb(0xF2, 0xF2, 0xF4);

    private static readonly Color highlightColor = Color.FromRgb(0xFF, 0xC8, 0x3D);

    private static readonly Color hoverColor = Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF);

    private static readonly Color smallItemsColor = Color.FromArgb(0x99, 0x80, 0x80, 0x88);

    private static readonly Color hiddenColor = FileCategoryInfo.GetColor(FileCategory.Hidden);

    public static readonly Brush Background = Brushes.Transparent;

    public static readonly Brush Center = CreateSolid(centerColor);

    public static readonly Brush Label = CreateSolid(labelColor);

    public static readonly Brush Highlight = CreateSolid(highlightColor);

    public static readonly Brush Selection = Brushes.White;

    public static readonly Brush Hover = CreateSolid(hoverColor);

    public static readonly Brush SmallItems = CreateSolid(smallItemsColor);

    public static readonly Brush HiddenSpace = CreateStripes(
        SunburstColors.Scale(hiddenColor, HiddenBaseShade),
        SunburstColors.Scale(hiddenColor, HiddenStripeShade),
        HiddenStripeWidth);

    private static Brush CreateSolid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush CreateStripes(Color background, Color stripe, double stripeWidth)
    {
        var tile = new Rect(0.0, 0.0, PatternTileSize, PatternTileSize);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(CreateSolid(background), null, new RectangleGeometry(tile)));
        drawing.Children.Add(new GeometryDrawing(null, new Pen(CreateSolid(stripe), stripeWidth), CreateDiagonals()));
        var brush = new DrawingBrush(drawing);
        brush.TileMode = TileMode.Tile;
        brush.Viewport = tile;
        brush.ViewportUnits = BrushMappingMode.Absolute;
        brush.Viewbox = tile;
        brush.ViewboxUnits = BrushMappingMode.Absolute;
        brush.Freeze();
        return brush;
    }

    private static Geometry CreateDiagonals()
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            // Neighbouring copies fill the tile corners so stripes stay continuous across tiles.
            for (int offset = -NeighbourTiles; offset <= NeighbourTiles; offset++)
            {
                double left = offset * PatternTileSize;
                double right = left + PatternTileSize;
                context.BeginFigure(new Point(left, 0.0), false, false);
                context.LineTo(new Point(right, PatternTileSize), true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }
}
