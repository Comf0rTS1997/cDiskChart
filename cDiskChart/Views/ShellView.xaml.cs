using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace cDiskChart.Views;

/// <summary>The window content as a control, so it can be rendered and measured without a window.</summary>
public partial class ShellView : UserControl
{
    private IInputElement? focusBeforeDialog;

    public ShellView()
    {
        InitializeComponent();
    }

    // Like Fluent's ContentDialog, the card takes the keyboard while open and hands it back when closed.
    private void OnDialogHostIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            focusBeforeDialog = Keyboard.FocusedElement;

            // Runs once layout has built the dialog's template and the command requery has enabled its buttons.
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, FocusDialog);
            return;
        }

        RestoreFocus();
    }

    // Delete hides itself once the run starts, so the keyboard moves on to Cancel instead of being lost.
    private void OnDialogDestructiveButtonIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue || !DialogHost.IsVisible)
        {
            return;
        }

        DialogCloseButton.Focus();
    }

    private void FocusDialog()
    {
        // A destructive dialog starts on Close, as a ContentDialog whose default button is Close, so Enter never confirms by accident.
        if (DialogDestructiveButton.IsVisible)
        {
            DialogCloseButton.Focus();
            return;
        }

        DialogCard.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void RestoreFocus()
    {
        var previous = focusBeforeDialog;
        focusBeforeDialog = null;
        if (previous is not UIElement { IsVisible: true } element)
        {
            return;
        }

        element.Focus();
    }
}
