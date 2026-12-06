using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace cDiskChart.Controls;

/// <summary>The fine grain Windows 11 acrylic lays over its blur, as one shared tile of black and white specks.</summary>
internal static class AcrylicLayerNoise
{
    private const int TileSize = 128;
    private const int BytesPerPixel = 4;
    private const double Dpi = 96;

    // A fixed seed keeps the grain identical on every run, so screenshots and renders compare cleanly.
    private const int Seed = 20261120;

    private const byte Opaque = 255;

    public static readonly Brush Brush = CreateBrush();

    private static Brush CreateBrush()
    {
        var pixels = new byte[TileSize * TileSize * BytesPerPixel];
        var random = new Random(Seed);
        for (var offset = 0; offset < pixels.Length; offset += BytesPerPixel)
        {
            var shade = (byte)random.Next(Opaque + 1);
            pixels[offset] = shade;
            pixels[offset + 1] = shade;
            pixels[offset + 2] = shade;
            pixels[offset + 3] = Opaque;
        }

        var tile = BitmapSource.Create(TileSize, TileSize, Dpi, Dpi, PixelFormats.Bgra32, null, pixels, TileSize * BytesPerPixel);
        tile.Freeze();
        var brush = new ImageBrush(tile)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, TileSize, TileSize),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
        };
        brush.Freeze();
        return brush;
    }
}
