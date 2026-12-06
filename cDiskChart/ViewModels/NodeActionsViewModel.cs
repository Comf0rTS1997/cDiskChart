using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>One instance serves every row and slice, so the target node arrives as the command parameter.</summary>
public sealed class NodeActionsViewModel
{
    private const string ActionFailedTitle = "Action failed";

    private readonly IDialogService dialogs;

    public NodeActionsViewModel(IFileActionService fileActions, IDialogService dialogs, CollectorViewModel collector, NodeDeleter deleter, ICommand openPathCommand)
        : this(fileActions, dialogs, collector, deleter, openPathCommand, true)
    {
    }

    public NodeActionsViewModel(IFileActionService fileActions, IDialogService dialogs, CollectorViewModel collector, NodeDeleter deleter, ICommand openPathCommand, bool allowsRemoval)
    {
        this.dialogs = dialogs;
        AllowsRemoval = allowsRemoval;
        RevealCommand = CreateFileCommand(node => fileActions.RevealInExplorer(node.FullPath));
        OpenCommand = CreateFileCommand(node => fileActions.Open(node.FullPath));
        CopyPathCommand = CreateFileCommand(node => fileActions.CopyPath(node.FullPath));
        PropertiesCommand = CreateFileCommand(node => fileActions.ShowProperties(node.FullPath));
        AddToCollectorCommand = new MvvmRelayCommand<FileNode>(collector.Add, node => allowsRemoval && collector.CanAdd(node));
        DeleteCommand = new MvvmAsyncCommand(
            parameter => deleter.DeleteAsync(new[] { (FileNode)parameter! }),
            parameter => allowsRemoval && parameter is FileNode node && deleter.IsActionable(node) && !deleter.IsBusy);
        ScanFolderCommand = new MvvmRelayCommand<FileNode>(
            node => openPathCommand.Execute(node.FullPath),
            node => node.IsDirectory && !node.IsSynthetic && !deleter.IsBusy && openPathCommand.CanExecute(node.FullPath));
    }

    /// <summary>False on a growth screen, where sizes are growth and deleting would confirm a misleading size.</summary>
    public bool AllowsRemoval { get; }

    public ICommand RevealCommand { get; }

    public ICommand OpenCommand { get; }

    public ICommand CopyPathCommand { get; }

    public ICommand PropertiesCommand { get; }

    public ICommand AddToCollectorCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ScanFolderCommand { get; }

    private ICommand CreateFileCommand(Action<FileNode> action)
    {
        return new MvvmRelayCommand<FileNode>(node => RunShellAction(action, node), node => !node.IsSynthetic);
    }

    private void RunShellAction(Action<FileNode> action, FileNode node)
    {
        try
        {
            action(node);
        }
        catch (Exception exception) when (exception is ExternalException or IOException or UnauthorizedAccessException)
        {
            // Missing file associations, a busy clipboard or a vanished path are user-facing, not fatal.
            dialogs.ShowError(ActionFailedTitle, exception.Message);
        }
    }
}
