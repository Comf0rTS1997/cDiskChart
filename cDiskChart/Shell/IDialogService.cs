namespace cDiskChart.Shell;

/// <summary>Behind an interface so view models stay free of window types and stay testable.</summary>
public interface IDialogService
{
    string? PickFolder(string title);

    string? PickSaveFile(string title, string filter, string defaultFileName);

    bool Confirm(string title, string message);

    void ShowError(string title, string message);

    void ShowInfo(string title, string message);
}
