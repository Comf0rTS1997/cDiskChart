using System.IO;
using System.Reflection;

namespace cDiskChart.ViewModels;

/// <summary>Reads the license texts the project embeds into its assembly, so About works offline.</summary>
internal static class AboutLegalText
{
    /// <summary>Matches the LogicalName of the license's AboutLegalText item in cDiskChart.csproj.</summary>
    internal const string LicenseResourceName = "cDiskChart.About.License.txt";

    /// <summary>Matches the LogicalName of the notices' AboutLegalText item in cDiskChart.csproj.</summary>
    internal const string NoticesResourceName = "cDiskChart.About.ThirdPartyNotices.md";

    internal static string Read(Assembly product, string resourceName)
    {
        var stream = product.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"{product.GetName().Name} does not embed {resourceName}.");
        using (var reader = new StreamReader(stream))
        {
            return reader.ReadToEnd();
        }
    }
}
