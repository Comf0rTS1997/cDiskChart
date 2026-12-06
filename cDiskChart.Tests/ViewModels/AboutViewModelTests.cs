using System.ComponentModel;
using System.Reflection;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class AboutViewModelTests
{
    private const string Owner = "comf0rts";
    private const string LicenseTitle = "License";
    private const string NoticesTitle = "Third-party notices";

    private static readonly Assembly Product = typeof(AboutViewModel).Assembly;

    // The test project sets no Copyright, so its assembly lacks the attribute and embeds no legal texts.
    private static readonly Assembly AssemblyWithoutMetadata = typeof(AboutViewModelTests).Assembly;

    [Fact]
    public void ReadVersion_IsTheInformationalVersionWithoutBuildMetadata()
    {
        var informational = Product.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        var version = AboutViewModel.ReadVersion(Product);

        Assert.NotEmpty(version);
        Assert.DoesNotContain('+', version);
        Assert.StartsWith(version, informational);
    }

    [Fact]
    public void VersionText_NamesTheProductVersion()
    {
        var about = new AboutViewModel(Product);

        Assert.Equal("Version " + AboutViewModel.ReadVersion(Product), about.VersionText);
        Assert.Equal("About", about.Title);
    }

    [Fact]
    public void ProductNameAndCopyright_AreReadFromTheAssembly()
    {
        var about = new AboutViewModel(Product);

        Assert.Equal(Product.GetCustomAttribute<AssemblyProductAttribute>()!.Product, about.ProductName);
        Assert.Equal("cDiskChart", about.ProductName);
        Assert.Equal(Product.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright, about.CopyrightText);
        Assert.Contains("2026 " + Owner, about.CopyrightText);
    }

    [Fact]
    public void ReadCopyright_WithoutTheAttribute_FailsLoudly()
    {
        Assert.Throws<InvalidOperationException>(() => AboutViewModel.ReadCopyright(AssemblyWithoutMetadata));
    }

    [Fact]
    public void LegalTexts_AreEmbeddedAndNotEmpty()
    {
        var license = AboutLegalText.Read(Product, AboutLegalText.LicenseResourceName);
        var notices = AboutLegalText.Read(Product, AboutLegalText.NoticesResourceName);

        Assert.StartsWith("MIT License", license);
        Assert.Contains("Copyright (c) 2026 " + Owner, license);
        Assert.Contains("## Distributed with the app", notices);
        Assert.Contains("## Development and test only (not distributed)", notices);
    }

    [Fact]
    public void ReadLegalText_ThatIsNotEmbedded_FailsLoudly()
    {
        Assert.Throws<InvalidOperationException>(() => AboutLegalText.Read(AssemblyWithoutMetadata, AboutLegalText.LicenseResourceName));
    }

    [Fact]
    public void Opening_ShowsTheOverview()
    {
        var about = new AboutViewModel(Product);

        Assert.Null(about.Document);
        Assert.False(about.IsDocumentShown);
        Assert.False(about.ShowOverviewCommand.CanExecute(null));
    }

    [Fact]
    public void ShowLicense_ShowsTheMitLicenseInPlaceOfTheOverview()
    {
        var about = new AboutViewModel(Product);
        var changed = RecordChanges(about);

        about.ShowLicenseCommand.Execute(null);

        var license = Assert.IsType<AboutDocument>(about.Document);
        Assert.True(about.IsDocumentShown);
        Assert.True(about.ShowOverviewCommand.CanExecute(null));
        Assert.Equal(LicenseTitle, license.Title);
        Assert.Equal(new AboutDocumentBlock(AboutDocumentBlockKind.Paragraph, "MIT License"), license.Blocks[0]);
        Assert.Contains(license.Blocks, block => block.Text == "Copyright (c) 2026 " + Owner);
        Assert.Equal(new[] { nameof(AboutViewModel.Document), nameof(AboutViewModel.IsDocumentShown) }, changed);
    }

    [Fact]
    public void ShowNotices_ShowsTheThirdPartyNoticesByPart()
    {
        var about = new AboutViewModel(Product);

        about.ShowNoticesCommand.Execute(null);

        var notices = Assert.IsType<AboutDocument>(about.Document);
        var headings = notices.Blocks.Where(block => block.Kind == AboutDocumentBlockKind.Heading).Select(block => block.Text);
        Assert.Equal(NoticesTitle, notices.Title);
        Assert.Equal(new[] { "Distributed with the app", "Development and test only (not distributed)", "Fonts" }, headings);
        Assert.Contains(notices.Blocks, block => block.Kind == AboutDocumentBlockKind.ListItem);
    }

    [Fact]
    public void ShowOverview_GoesBackFromALegalText()
    {
        var about = new AboutViewModel(Product);
        about.ShowNoticesCommand.Execute(null);

        about.ShowOverviewCommand.Execute(null);

        Assert.Null(about.Document);
        Assert.False(about.IsDocumentShown);
        Assert.False(about.ShowOverviewCommand.CanExecute(null));
    }

    [Fact]
    public void ShowNotices_WhileTheLicenseShows_SwitchesStraightToTheNotices()
    {
        var about = new AboutViewModel(Product);
        about.ShowLicenseCommand.Execute(null);

        about.ShowNoticesCommand.Execute(null);

        Assert.Equal(NoticesTitle, about.Document!.Title);
    }

    private static List<string?> RecordChanges(INotifyPropertyChanged source)
    {
        var changed = new List<string?>();
        source.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        return changed;
    }
}
