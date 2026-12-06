using System.Collections.Frozen;
using System.IO;
using System.Windows.Media;

namespace cDiskChart.Models;

public static class FileCategoryInfo
{
    private static readonly FrozenDictionary<string, FileCategory> extensionMap = BuildExtensionMap();

    private const int MaxPackedLength = 8;
    private const int BitsPerPackedChar = 8;
    private const char MaxAsciiChar = '\u007F';

    // Extensions packed into a ulong let the scanner classify millions of files without allocating a string each.
    private static readonly FrozenDictionary<ulong, FileCategory> packedExtensionMap = BuildPackedExtensionMap();

    private static readonly FrozenDictionary<FileCategory, string> displayNames = new Dictionary<FileCategory, string>
    {
        [FileCategory.Folder] = "Folders",
        [FileCategory.Documents] = "Documents",
        [FileCategory.Images] = "Images",
        [FileCategory.Video] = "Video",
        [FileCategory.Audio] = "Audio",
        [FileCategory.Archives] = "Archives",
        [FileCategory.Code] = "Code",
        [FileCategory.Applications] = "Applications",
        [FileCategory.System] = "System",
        [FileCategory.Other] = "Other",
        [FileCategory.FreeSpace] = "Free space",
        [FileCategory.Hidden] = "Hidden space",
    }.ToFrozenDictionary();

    // Mid-saturation hues chosen to stay distinct and readable on a dark background.
    private static readonly FrozenDictionary<FileCategory, Color> colors = new Dictionary<FileCategory, Color>
    {
        [FileCategory.Folder] = Color.FromRgb(0x4F, 0x8E, 0xF7),
        [FileCategory.Documents] = Color.FromRgb(0xF2, 0xC1, 0x4E),
        [FileCategory.Images] = Color.FromRgb(0xE6, 0x6A, 0xA8),
        [FileCategory.Video] = Color.FromRgb(0xE5, 0x53, 0x4B),
        [FileCategory.Audio] = Color.FromRgb(0xB5, 0x7E, 0xDC),
        [FileCategory.Archives] = Color.FromRgb(0xF0, 0x8A, 0x3C),
        [FileCategory.Code] = Color.FromRgb(0x2E, 0xC4, 0xB6),
        [FileCategory.Applications] = Color.FromRgb(0x7B, 0xC9, 0x5A),
        [FileCategory.System] = Color.FromRgb(0x8C, 0x9E, 0xB5),
        [FileCategory.Other] = Color.FromRgb(0xC9, 0xA2, 0x7E),
        [FileCategory.FreeSpace] = Color.FromRgb(0x3A, 0x3F, 0x47),
        [FileCategory.Hidden] = Color.FromRgb(0x6B, 0x6F, 0x78),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<FileCategory, Brush> brushes = colors.ToFrozenDictionary(
        pair => pair.Key,
        pair => CreateFrozenBrush(pair.Value));

    /// <summary>Takes the leading dot, matching Path.GetExtension, so callers pass its result directly.</summary>
    public static FileCategory FromExtension(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return FileCategory.Other;
        }

        return extensionMap.TryGetValue(extension, out var category) ? category : FileCategory.Other;
    }

    internal static FileCategory FromFileName(string fileName)
    {
        var extension = Path.GetExtension(fileName.AsSpan());
        if (extension.Length > MaxPackedLength + 1)
        {
            return FromExtension(extension.ToString());
        }

        if (extension.Length <= 1 || !TryPack(extension[1..], out var key))
        {
            return FileCategory.Other;
        }

        return packedExtensionMap.TryGetValue(key, out var category) ? category : FileCategory.Other;
    }

    public static string GetDisplayName(FileCategory category)
    {
        return displayNames[category];
    }

    public static Color GetColor(FileCategory category)
    {
        return colors[category];
    }

    /// <summary>Frozen and shared so every arc of a category reuses one brush across threads.</summary>
    public static Brush GetBrush(FileCategory category)
    {
        return brushes[category];
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static FrozenDictionary<string, FileCategory> BuildExtensionMap()
    {
        var map = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);
        AddExtensions(map, FileCategory.Documents, ".txt", ".md", ".pdf", ".doc", ".docx", ".rtf", ".odt", ".xls", ".xlsx", ".csv", ".ods", ".ppt", ".pptx", ".odp", ".epub", ".mobi", ".tex", ".pages", ".numbers", ".key", ".one", ".vsdx", ".xps", ".msg", ".eml", ".pst", ".ost");
        AddExtensions(map, FileCategory.Images, ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".svg", ".ico", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng", ".psd", ".ai", ".eps", ".xcf");
        AddExtensions(map, FileCategory.Video, ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".mpg", ".mpeg", ".3gp", ".m2ts", ".mts", ".vob");
        AddExtensions(map, FileCategory.Audio, ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma", ".opus", ".aiff", ".aif", ".mid", ".midi", ".ape");
        AddExtensions(map, FileCategory.Archives, ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".lz", ".lzma", ".cab", ".jar", ".iso", ".img", ".vhd", ".vhdx", ".vmdk", ".dmg", ".wim", ".nupkg");
        AddExtensions(map, FileCategory.Code, ".cs", ".xaml", ".csproj", ".sln", ".props", ".targets", ".c", ".h", ".cpp", ".hpp", ".cc", ".java", ".kt", ".py", ".js", ".ts", ".tsx", ".jsx", ".go", ".rs", ".rb", ".php", ".swift", ".sql", ".sh", ".ps1", ".psm1", ".bat", ".cmd", ".json", ".xml", ".yaml", ".yml", ".toml", ".html", ".htm", ".css", ".scss", ".vue", ".lua", ".dart", ".scala", ".fs", ".vb", ".pdb", ".lib", ".obj");
        AddExtensions(map, FileCategory.Applications, ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".apk", ".dll", ".ocx");
        AddExtensions(map, FileCategory.System, ".sys", ".drv", ".tmp", ".log", ".etl", ".evtx", ".dmp", ".mdmp", ".cat", ".mui", ".manifest", ".pf", ".blf", ".regtrans-ms", ".ini", ".config", ".dat", ".cache", ".bak", ".ttf", ".otf", ".fon", ".nls");
        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static FrozenDictionary<ulong, FileCategory> BuildPackedExtensionMap()
    {
        var packed = new Dictionary<ulong, FileCategory>();
        foreach (var (extension, category) in extensionMap)
        {
            if (extension.Length <= MaxPackedLength + 1 && TryPack(extension.AsSpan(1), out var key))
            {
                packed.Add(key, category);
            }
        }

        return packed.ToFrozenDictionary();
    }

    // Lossless for up to eight ASCII characters; anything else cannot be a known extension.
    private static bool TryPack(ReadOnlySpan<char> letters, out ulong key)
    {
        key = 0;
        foreach (var letter in letters)
        {
            if (letter > MaxAsciiChar)
            {
                return false;
            }

            key = (key << BitsPerPackedChar) | char.ToLowerInvariant(letter);
        }

        return true;
    }

    private static void AddExtensions(Dictionary<string, FileCategory> map, FileCategory category, params string[] extensions)
    {
        foreach (var extension in extensions)
        {
            map.Add(extension, category);
        }
    }
}
