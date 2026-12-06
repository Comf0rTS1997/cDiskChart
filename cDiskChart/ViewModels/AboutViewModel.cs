using System.Globalization;
using System.Reflection;
using System.Windows.Input;
using cDiskChart.Mvvm;

namespace cDiskChart.ViewModels;

/// <summary>Names the running build, so a report can say which version it came from, and shows the license texts it ships.</summary>
public sealed class AboutViewModel : ShellDialogViewModel
{
    private const string DialogTitle = "About";
    private const string VersionFormat = "Version {0}";
    private const char BuildMetadataSeparator = '+';
    private const string LicenseTitle = "License";
    private const string NoticesTitle = "Third-party notices";

    private readonly Assembly product;
    private AboutDocument? document;

    public AboutViewModel(Assembly product)
    {
        this.product = product;
        ProductName = ReadProductName(product);
        VersionText = string.Format(CultureInfo.CurrentCulture, VersionFormat, ReadVersion(product));
        CopyrightText = ReadCopyright(product);
        ShowLicenseCommand = new MvvmRelayCommand(() => ShowDocument(LicenseTitle, AboutLegalText.LicenseResourceName));
        ShowNoticesCommand = new MvvmRelayCommand(() => ShowDocument(NoticesTitle, AboutLegalText.NoticesResourceName));
        ShowOverviewCommand = new MvvmRelayCommand(() => Document = null, () => IsDocumentShown);
    }

    public override string Title => DialogTitle;

    public string ProductName { get; }

    public string VersionText { get; }

    public string CopyrightText { get; }

    /// <summary>The legal text shown in place of the overview, or null while the overview shows.</summary>
    public AboutDocument? Document
    {
        get => document;
        private set
        {
            if (SetProperty(ref document, value, nameof(Document)))
            {
                OnPropertyChanged(nameof(IsDocumentShown));
            }
        }
    }

    public bool IsDocumentShown => Document is not null;

    public ICommand ShowLicenseCommand { get; }

    public ICommand ShowNoticesCommand { get; }

    /// <summary>Goes back from a legal text to the overview.</summary>
    public ICommand ShowOverviewCommand { get; }

    /// <summary>The informational version without build metadata, else the assembly version.</summary>
    internal static string ReadVersion(Assembly product)
    {
        var informational = product.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            // The SDK appends "+<commit hash>", which is noise to a user reading the dialog.
            return informational.Split(BuildMetadataSeparator)[0];
        }

        var version = product.GetName().Version ?? throw new InvalidOperationException($"{product.GetName().Name} carries no version.");
        return version.ToString();
    }

    internal static string ReadProductName(Assembly product)
    {
        return ReadRequiredAttribute<AssemblyProductAttribute>(product, attribute => attribute.Product, "product name");
    }

    internal static string ReadCopyright(Assembly product)
    {
        return ReadRequiredAttribute<AssemblyCopyrightAttribute>(product, attribute => attribute.Copyright, "copyright");
    }

    private static string ReadRequiredAttribute<TAttribute>(Assembly product, Func<TAttribute, string> read, string description)
        where TAttribute : Attribute
    {
        var attribute = product.GetCustomAttribute<TAttribute>();
        var value = attribute is null ? null : read(attribute);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{product.GetName().Name} carries no {description}.");
        }

        return value;
    }

    private void ShowDocument(string title, string resourceName)
    {
        Document = AboutDocument.Parse(title, AboutLegalText.Read(product, resourceName));
    }
}
