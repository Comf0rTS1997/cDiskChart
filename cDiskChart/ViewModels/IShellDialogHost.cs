namespace cDiskChart.ViewModels;

/// <summary>Lets a screen show a dialog in the shell's host without knowing the shell, so it stays testable.</summary>
public interface IShellDialogHost
{
    /// <summary>False when another dialog is already open, since the host shows one at a time.</summary>
    bool TryShow(ShellDialogViewModel dialog);

    /// <summary>Does nothing unless this dialog is the one shown, so a late close never hides another.</summary>
    void Close(ShellDialogViewModel dialog);
}
