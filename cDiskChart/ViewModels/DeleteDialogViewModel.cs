using System.Globalization;
using System.Windows.Input;
using cDiskChart.Models;
using cDiskChart.Mvvm;
using cDiskChart.Services;

namespace cDiskChart.ViewModels;

/// <summary>Asks before a permanent delete, then shows its progress in the same card until the run ends.</summary>
public sealed class DeleteDialogViewModel : ShellDialogViewModel, IDisposable
{
    private const string WarningText = "This cannot be undone. Nothing goes to the Recycle Bin.";
    private const string ConfirmTitle = "Delete permanently?";
    private const string DeletingTitle = "Deleting…";
    private const string DeleteText = "Delete";
    private const string CancelText = "Cancel";
    private const string SingleItemFormat = "\"{0}\" ({1}) will be deleted permanently.";
    private const string ManyItemsFormat = "{0:N0} items ({1}) will be deleted permanently.";
    private const string ProgressFormat = "Deleting {0:N0} of {1:N0} files · {2} of {3}";
    private const string StoppingText = "Stopping after the current file…";

    private readonly TimeProvider clock;
    private readonly DeleteEstimator estimator;
    private readonly TaskCompletionSource<bool> confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource cancellation = new();
    private readonly MvvmRelayCommand deleteCommand;
    private readonly long totalFiles;
    private readonly long totalBytes;
    private long startTimestamp;
    private bool isDeleting;
    private double fraction;
    private string progressText = string.Empty;
    private string etaText = string.Empty;

    public DeleteDialogViewModel(IReadOnlyList<FileNode> targets, TimeProvider clock)
    {
        this.clock = clock;
        totalFiles = targets.Sum(node => node.FileCount);
        totalBytes = targets.Sum(node => node.Size);
        estimator = new DeleteEstimator(totalFiles);
        Message = targets.Count == 1
            ? string.Format(CultureInfo.CurrentCulture, SingleItemFormat, targets[0].Name, SizeFormatter.Format(totalBytes))
            : string.Format(CultureInfo.CurrentCulture, ManyItemsFormat, targets.Count, SizeFormatter.Format(totalBytes));
        deleteCommand = new MvvmRelayCommand(BeginDeleting, () => !isDeleting);
    }

    public override string Title => isDeleting ? DeletingTitle : ConfirmTitle;

    public override ICommand? DestructiveCommand => isDeleting ? null : deleteCommand;

    public override string DestructiveText => DeleteText;

    public override string CloseText => CancelText;

    /// <summary>Names the item, or counts them, with the total size the scan saw.</summary>
    public string Message { get; }

    public string Warning => WarningText;

    public bool IsDeleting => isDeleting;

    /// <summary>Files done over files the scan saw, since deleting costs per file.</summary>
    public double Fraction
    {
        get => fraction;
        private set => SetProperty(ref fraction, value, nameof(Fraction));
    }

    public string ProgressText
    {
        get => progressText;
        private set => SetProperty(ref progressText, value, nameof(ProgressText));
    }

    /// <summary>Empty until the rate is stable, so no wild first guess is ever shown.</summary>
    public string EtaText
    {
        get => etaText;
        private set => SetProperty(ref etaText, value, nameof(EtaText));
    }

    /// <summary>True once Delete is chosen, false once the dialog is cancelled or closed before that.</summary>
    public Task<bool> Confirmation => confirmation.Task;

    /// <summary>Cancelled by Cancel, Esc or Close while deleting; the run stops after its current file.</summary>
    public CancellationToken Cancellation => cancellation.Token;

    public override bool RequestClose()
    {
        if (!isDeleting)
        {
            confirmation.TrySetResult(false);
            return true;
        }

        // The deleter closes the dialog once the tree matches the disk again.
        if (!cancellation.IsCancellationRequested)
        {
            cancellation.Cancel();
            EtaText = StoppingText;
        }

        return false;
    }

    /// <summary>Public so tests can drive the dialog without the Progress&lt;T&gt; dispatcher hop.</summary>
    public void Report(DeleteProgress progress)
    {
        // The disk can hold more than the scan saw, so the counts stop at the scan's totals.
        var files = Math.Min(progress.Files, totalFiles);
        var bytes = Math.Min(progress.Bytes, totalBytes);
        Fraction = totalFiles == 0 ? 0 : (double)files / totalFiles;
        ProgressText = string.Format(CultureInfo.CurrentCulture, ProgressFormat, files, totalFiles, SizeFormatter.Format(bytes), SizeFormatter.Format(totalBytes));
        var remaining = estimator.Update(progress.Files, clock.GetElapsedTime(startTimestamp));
        if (cancellation.IsCancellationRequested)
        {
            return;
        }

        EtaText = remaining is { } left ? ScanningFormat.FormatRemaining(left) : string.Empty;
    }

    public void Dispose()
    {
        cancellation.Dispose();
    }

    private void BeginDeleting()
    {
        // A relay command runs even when disabled, so a second Delete must not restart the clock.
        if (isDeleting)
        {
            return;
        }

        isDeleting = true;
        startTimestamp = clock.GetTimestamp();
        Report(default);
        OnPropertyChanged(nameof(IsDeleting));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(DestructiveCommand));
        confirmation.TrySetResult(true);
    }
}
