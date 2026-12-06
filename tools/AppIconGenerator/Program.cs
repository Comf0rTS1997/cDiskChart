using System.IO;
using System.Text;
using System.Windows.Media.Imaging;

namespace AppIconGenerator;

/// <summary>Renders the SVG masters in art/ into the app's multi-size ICO, logo PNGs and logo XAML, plus PNG previews.</summary>
internal static class Program
{
    internal const string AssetsFolder = "Assets";
    internal const int HighDpiScale = 2;
    private const string ThemesFolder = "Themes";
    private const string IconFileName = "AppIcon.ico";
    private const string LogoXamlFileName = "AppLogo.xaml";
    private const string FullMaster = "dc.svg";
    private const string SmallMaster = "dc-small.svg";
    private const int SmallMasterMaxSize = 36;
    private static readonly int[] iconSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    // Each key is rendered at twice its largest on-screen size, so it stays sharp at 200 % scaling.
    private static readonly LogoImage[] logoImages =
    [
        new("AppLogoImage", 64),
        new("AppLogoSmallImage", 16),
    ];

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("usage: AppIconGenerator <art-dir> <app-project-dir> <preview-dir>");
            return 1;
        }

        var sizes = iconSizes.Concat(logoImages.Select(image => image.PixelSize)).Distinct().Order().ToList();
        var requests = sizes.Select(size => new RenderRequest(MasterFor(args[0], size), size)).ToList();
        var renders = MasterRenderer.Render(requests);
        var bySize = sizes.Zip(renders).ToDictionary(pair => pair.First, pair => pair.Second);
        var assetsDirectory = Directory.CreateDirectory(Path.Combine(args[1], AssetsFolder)).FullName;
        var themesDirectory = Directory.CreateDirectory(Path.Combine(args[1], ThemesFolder)).FullName;
        var frames = iconSizes.Select(size => bySize[size]).ToList();
        IconFile.Write(Path.Combine(assetsDirectory, IconFileName), frames);
        foreach (var image in logoImages)
        {
            SavePng(Path.Combine(assetsDirectory, image.FileName), bySize[image.PixelSize]);
        }

        File.WriteAllText(Path.Combine(themesDirectory, LogoXamlFileName), LogoXaml.Write(logoImages), new UTF8Encoding(true));
        WritePreviews(args[2], frames);
        Console.WriteLine($"wrote {IconFileName} ({frames.Count} sizes), {logoImages.Length} logo PNGs and {LogoXamlFileName} under {args[1]}, previews in {args[2]}");
        return 0;
    }

    // The small master is drawn for tiny sizes, where the full one's drive and second ring turn to mush.
    private static string MasterFor(string artDirectory, int size)
    {
        return Path.GetFullPath(Path.Combine(artDirectory, size <= SmallMasterMaxSize ? SmallMaster : FullMaster));
    }

    // Every icon size on a light and a dark backdrop, so the result can be judged at a glance.
    private static void WritePreviews(string directory, IReadOnlyList<BitmapSource> frames)
    {
        Directory.CreateDirectory(directory);
        foreach (var frame in frames)
        {
            SavePng(Path.Combine(directory, $"icon-{frame.PixelWidth}.png"), frame);
        }

        SavePng(Path.Combine(directory, "sheet.png"), PreviewSheet.Compose(frames));
    }

    internal static void SavePng(string path, BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}

internal sealed record LogoImage(string Key, int DisplaySize)
{
    public int PixelSize => DisplaySize * Program.HighDpiScale;

    public string FileName => $"AppLogo-{PixelSize}.png";
}
