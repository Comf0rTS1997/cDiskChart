using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AppIconGenerator;

/// <summary>32-bit DIB frames below 256 px for every ICO reader, PNG for 256 px as Windows expects.</summary>
internal static class IconFile
{
    private const int PngThreshold = 256;
    private const int HeaderSize = 6;
    private const int EntrySize = 16;
    private const int InfoHeaderSize = 40;
    private const int BitsPerPixel = 32;
    private const int BytesPerPixel = 4;
    private const short IconType = 1;

    public static void Write(string path, IReadOnlyList<BitmapSource> frames)
    {
        var images = frames.Select(Encode).ToList();
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write((short)0);
        writer.Write(IconType);
        writer.Write((short)frames.Count);
        var offset = HeaderSize + (EntrySize * frames.Count);
        for (var i = 0; i < frames.Count; i++)
        {
            var size = frames[i].PixelWidth;
            writer.Write((byte)(size >= PngThreshold ? 0 : size));
            writer.Write((byte)(size >= PngThreshold ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)BitsPerPixel);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }

        foreach (var image in images)
        {
            writer.Write(image);
        }
    }

    private static byte[] Encode(BitmapSource frame)
    {
        return frame.PixelWidth >= PngThreshold ? EncodePng(frame) : EncodeDib(frame);
    }

    private static byte[] EncodePng(BitmapSource frame)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // Straight-alpha BGRA rows bottom-up, then an all-zero AND mask because alpha carries the transparency.
    private static byte[] EncodeDib(BitmapSource frame)
    {
        var size = frame.PixelWidth;
        var stride = size * BytesPerPixel;
        var pixels = new byte[stride * size];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);
        var maskStride = ((size + 31) / 32) * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(InfoHeaderSize);
        writer.Write(size);
        writer.Write(size * 2);
        writer.Write((short)1);
        writer.Write((short)BitsPerPixel);
        writer.Write(0);
        writer.Write(pixels.Length + (maskStride * size));
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        for (var row = size - 1; row >= 0; row--)
        {
            writer.Write(pixels, row * stride, stride);
        }

        writer.Write(new byte[maskStride * size]);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>Lays every icon size side by side on a light and a dark strip, each also blown up 4x without smoothing.</summary>
internal static class PreviewSheet
{
    private const int Padding = 12;
    private const int Zoom = 4;
    private static readonly Color lightBackdrop = Color.FromRgb(0xF3, 0xF3, 0xF3);
    private static readonly Color darkBackdrop = Color.FromRgb(0x20, 0x20, 0x20);

    public static BitmapSource Compose(IReadOnlyList<BitmapSource> frames)
    {
        var small = frames.Where(frame => frame.PixelWidth <= 64).ToList();
        var stripHeight = (small.Max(frame => frame.PixelWidth) * Zoom) + small.Max(frame => frame.PixelWidth) + (Padding * 3);
        var width = small.Sum(frame => (frame.PixelWidth * Zoom) + Padding) + Padding;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            DrawStrip(context, small, 0, width, stripHeight, lightBackdrop);
            DrawStrip(context, small, stripHeight, width, stripHeight, darkBackdrop);
        }

        var bitmap = new RenderTargetBitmap(width, stripHeight * 2, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static void DrawStrip(DrawingContext context, IReadOnlyList<BitmapSource> frames, int top, int width, int height, Color backdrop)
    {
        context.DrawRectangle(new SolidColorBrush(backdrop), null, new Rect(0, top, width, height));
        var x = Padding;
        foreach (var frame in frames)
        {
            var size = frame.PixelWidth;
            context.DrawImage(frame, new Rect(x, top + Padding, size, size));
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.NearestNeighbor);
            using (var inner = group.Open())
            {
                inner.DrawImage(frame, new Rect(x, top + (Padding * 2) + size, size * Zoom, size * Zoom));
            }

            context.DrawDrawing(group);
            x += (size * Zoom) + Padding;
        }
    }
}
