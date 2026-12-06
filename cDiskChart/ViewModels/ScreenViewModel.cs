using cDiskChart.Mvvm;

namespace cDiskChart.ViewModels;

/// <summary>A shared base lets the status bar bind to whichever screen is shown.</summary>
public abstract class ScreenViewModel : MvvmObservableObject
{
    private string statusText = string.Empty;

    public string StatusText
    {
        get => statusText;
        protected set => SetProperty(ref statusText, value, nameof(StatusText));
    }

    /// <summary>The heading the command row shows for this screen; empty shows none.</summary>
    public virtual string PageTitle => string.Empty;
}
