using cDiskChart.Models;

namespace cDiskChart.Tests;

public sealed class FileCategoryInfoTests
{
    [Theory]
    [InlineData(".mp4", FileCategory.Video)]
    [InlineData(".MP4", FileCategory.Video)]
    [InlineData(".Docx", FileCategory.Documents)]
    [InlineData(".jpg", FileCategory.Images)]
    [InlineData(".flac", FileCategory.Audio)]
    [InlineData(".7z", FileCategory.Archives)]
    [InlineData(".cs", FileCategory.Code)]
    [InlineData(".exe", FileCategory.Applications)]
    [InlineData(".sys", FileCategory.System)]
    [InlineData(".unknownext", FileCategory.Other)]
    [InlineData("", FileCategory.Other)]
    public void FromExtension_MapsCaseInsensitively(string extension, FileCategory expected)
    {
        Assert.Equal(expected, FileCategoryInfo.FromExtension(extension));
    }

    [Theory]
    [InlineData("photo.JPG", FileCategory.Images)]
    [InlineData("backup.tar.gz", FileCategory.Archives)]
    [InlineData("notes.manifest", FileCategory.System)]
    [InlineData("journal.regtrans-ms", FileCategory.System)]
    [InlineData("setup.msixbundle", FileCategory.Applications)]
    [InlineData("café.mp4", FileCategory.Video)]
    [InlineData("clip.mpé", FileCategory.Other)]
    [InlineData("README", FileCategory.Other)]
    [InlineData("trailing.", FileCategory.Other)]
    [InlineData("unknown.abcdefgh", FileCategory.Other)]
    public void FromFileName_AgreesWithTheExtensionLookup(string fileName, FileCategory expected)
    {
        Assert.Equal(expected, FileCategoryInfo.FromFileName(fileName));
        Assert.Equal(FileCategoryInfo.FromExtension(Path.GetExtension(fileName)), FileCategoryInfo.FromFileName(fileName));
    }

    [Fact]
    public void EveryCategoryHasNameDistinctColorAndFrozenBrush()
    {
        var categories = Enum.GetValues<FileCategory>();

        Assert.All(categories, category => Assert.False(string.IsNullOrWhiteSpace(FileCategoryInfo.GetDisplayName(category))));
        Assert.All(categories, category => Assert.True(FileCategoryInfo.GetBrush(category).IsFrozen));
        Assert.Equal(categories.Length, categories.Select(FileCategoryInfo.GetColor).Distinct().Count());
    }
}
