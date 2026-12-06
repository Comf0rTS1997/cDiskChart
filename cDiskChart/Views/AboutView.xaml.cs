using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace cDiskChart.Views;

public partial class AboutView : UserControl
{
    private IInputElement? focusBeforeDocument;

    public AboutView()
    {
        InitializeComponent();
    }

    // The link that opened a legal text hides with the overview, so the keyboard moves to Back and returns to the link afterwards.
    private void OnDocumentPanelIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            focusBeforeDocument = Keyboard.FocusedElement;
            DocumentScroller.ScrollToHome();

            // Runs once the command requery has enabled Back, which was disabled while the overview showed.
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, FocusBack);
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, RestoreFocus);
    }

    private void FocusBack()
    {
        BackButton.Focus();
    }

    private void RestoreFocus()
    {
        var previous = focusBeforeDocument;
        focusBeforeDocument = null;
        if (previous is not UIElement { IsVisible: true } element)
        {
            return;
        }

        element.Focus();
    }
}
