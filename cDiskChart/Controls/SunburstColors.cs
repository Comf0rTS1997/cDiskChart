using System.Windows.Media;

namespace cDiskChart.Controls;

internal static class SunburstColors
{
    private const double MaxChannel = 255.0;

    private const double DegreesPerSector = 30.0;

    private const double SectorCount = 12.0;

    private const double RedOffset = 0.0;

    private const double GreenOffset = 8.0;

    private const double BlueOffset = 4.0;

    private const double RampStart = 3.0;

    private const double RampEnd = 9.0;

    /// <summary>HSL lets each ring vary lightness while keeping its branch hue.</summary>
    public static Color FromHsl(double hue, double saturation, double lightness)
    {
        double clampedSaturation = Math.Clamp(saturation, 0.0, 1.0);
        double clampedLightness = Math.Clamp(lightness, 0.0, 1.0);
        return Color.FromRgb(
            Channel(HslComponent(RedOffset, hue, clampedSaturation, clampedLightness) * MaxChannel),
            Channel(HslComponent(GreenOffset, hue, clampedSaturation, clampedLightness) * MaxChannel),
            Channel(HslComponent(BlueOffset, hue, clampedSaturation, clampedLightness) * MaxChannel));
    }

    public static Color Scale(Color color, double factor)
    {
        return Color.FromArgb(color.A, Channel(color.R * factor), Channel(color.G * factor), Channel(color.B * factor));
    }

    public static Color Lighten(Color color, double amount)
    {
        return Color.FromArgb(color.A, Toward(color.R, amount), Toward(color.G, amount), Toward(color.B, amount));
    }

    public static Color Opaque(Color color)
    {
        return Color.FromRgb(color.R, color.G, color.B);
    }

    public static double Alpha(Color color)
    {
        return color.A / MaxChannel;
    }

    private static double HslComponent(double offset, double hue, double saturation, double lightness)
    {
        double sector = (offset + (SunburstLayout.NormalizeAngle(hue) / DegreesPerSector)) % SectorCount;
        double amplitude = saturation * Math.Min(lightness, 1.0 - lightness);
        double ramp = Math.Clamp(Math.Min(sector - RampStart, RampEnd - sector), -1.0, 1.0);
        return lightness - (amplitude * ramp);
    }

    private static byte Toward(byte channel, double amount)
    {
        return Channel(channel + ((MaxChannel - channel) * amount));
    }

    private static byte Channel(double value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0.0, MaxChannel));
    }
}
