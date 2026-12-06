using System.Globalization;
using System.Windows.Input;
using cDiskChart.Mvvm;

namespace cDiskChart.ViewModels;

/// <summary>A shared base lets the shell host any one dialog in its card under a common title and Close button.</summary>
public abstract class ShellDialogViewModel : MvvmObservableObject
{
    private const string DefaultCloseText = "Close";
    private const string CloseToolTipFormat = "{0} (Esc)";

    public abstract string Title { get; }

    /// <summary>Null hides the footer's critical button; while it shows, the dialog opens on Close so Enter never confirms by accident.</summary>
    public virtual ICommand? DestructiveCommand => null;

    public virtual string DestructiveText => string.Empty;

    public virtual string CloseText => DefaultCloseText;

    public string CloseToolTip => string.Format(CultureInfo.CurrentCulture, CloseToolTipFormat, CloseText);

    /// <summary>Close, Esc and the Close button all land here; false keeps the dialog open until its own work ends.</summary>
    public virtual bool RequestClose()
    {
        return true;
    }
}
