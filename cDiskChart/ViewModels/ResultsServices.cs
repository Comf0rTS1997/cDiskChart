using System.Windows.Input;
using cDiskChart.Services;
using cDiskChart.Shell;

namespace cDiskChart.ViewModels;

/// <summary>Grouped because every results screen needs the same services; keeps the constructor short.</summary>
public sealed record ResultsServices(IFileActionService FileActions, IDialogService Dialogs, IShellDialogHost DialogHost, IDriveService Drives, TimeProvider Clock, ICommand OpenPathCommand);
