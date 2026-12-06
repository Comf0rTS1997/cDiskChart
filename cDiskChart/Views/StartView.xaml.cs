using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cDiskChart.ViewModels;

namespace cDiskChart.Views;

/// <summary>Ticks the home rows' "Scanned … ago" notes while shown, opens the elevation notice's flyout on hover or keyboard focus, and takes folders dropped from Explorer.</summary>
public partial class StartView : UserControl
{
    // Long enough to cross from the notice into its flyout, short enough to still feel like hover.
    private const double NoticeCloseDelayMilliseconds = 300;

    private static readonly TimeSpan noticeCloseDelay = TimeSpan.FromMilliseconds(NoticeCloseDelayMilliseconds);

    private readonly DispatcherTimer ageTimer;
    private readonly DispatcherTimer noticeCloseTimer;
    private Window? window;
    private bool isNoticeKeyboardEngaged;
    private bool isNoticeSuppressed;

    // WPF hands every event of one drag the same data object, so its folder is read from disk once per drag.
    private IDataObject? dragData;
    private string? dragFolder;

    public StartView()
    {
        InitializeComponent();
        ageTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = StartViewModel.AgeRefreshInterval };
        ageTimer.Tick += OnAgeTimerTick;
        noticeCloseTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = noticeCloseDelay };
        noticeCloseTimer.Tick += OnNoticeCloseTimerTick;
        NoticePopup.CustomPopupPlacementCallback = PlaceAboveRightAligned;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    // Above the notice with right edges aligned, as the notice ends the row; below only when the screen has no room above.
    private static CustomPopupPlacement[] PlaceAboveRightAligned(Size popupSize, Size targetSize, Point offset)
    {
        var x = targetSize.Width - popupSize.Width;
        return new[]
        {
            new CustomPopupPlacement(new Point(x, -popupSize.Height - offset.Y), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(x, targetSize.Height + offset.Y), PopupPrimaryAxis.Horizontal),
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ageTimer.Start();
        window = Window.GetWindow(this);
        if (window is null)
        {
            return;
        }

        // A popup is a topmost window of its own, so it must not outlive the app being in front.
        window.Deactivated += OnWindowDeactivated;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ageTimer.Stop();
        CloseNotice();
        EndDrag();
        if (window is null)
        {
            return;
        }

        window.Deactivated -= OnWindowDeactivated;
        window = null;
    }

    private void OnAgeTimerTick(object? sender, EventArgs e)
    {
        (DataContext as StartViewModel)?.RefreshAges();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        CloseNotice();
    }

    private void OnNoticeMouseEnter(object sender, MouseEventArgs e)
    {
        isNoticeSuppressed = false;
        OpenNotice();
    }

    private void OnNoticeMouseLeave(object sender, MouseEventArgs e)
    {
        ScheduleNoticeClose();
    }

    // Focus that follows a click does not count, so a pointer user's flyout still closes when the pointer leaves.
    private void OnNoticeGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (InputManager.Current.MostRecentInputDevice is not KeyboardDevice)
        {
            return;
        }

        isNoticeKeyboardEngaged = true;
        OpenNotice();
    }

    private void OnNoticeLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (IsWithinNotice(e.NewFocus as DependencyObject))
        {
            return;
        }

        isNoticeKeyboardEngaged = false;
        isNoticeSuppressed = false;
        ScheduleNoticeClose();
    }

    // Enter or Space moves into the flyout, so its buttons are reachable without a pointer.
    private void OnNoticeClick(object sender, RoutedEventArgs e)
    {
        isNoticeSuppressed = false;
        OpenNotice();
        if (InputManager.Current.MostRecentInputDevice is not KeyboardDevice)
        {
            return;
        }

        NoticeFlyout.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    // Handled here, so Esc closes the flyout without also cancelling a running scan through the window's key binding.
    private void OnNoticePreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !NoticePopup.IsOpen)
        {
            return;
        }

        e.Handled = true;
        isNoticeSuppressed = true;
        var focusWasInFlyout = NoticeFlyout.IsKeyboardFocusWithin;
        CloseNotice();
        if (focusWasInFlyout)
        {
            NoticeButton.Focus();
        }
    }

    private void OnNoticeIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            return;
        }

        CloseNotice();
    }

    private void OnNoticeCloseTimerTick(object? sender, EventArgs e)
    {
        noticeCloseTimer.Stop();
        if (NoticeButton.IsMouseOver || NoticeFlyout.IsMouseOver || isNoticeKeyboardEngaged)
        {
            return;
        }

        CloseNotice();
    }

    private void OpenNotice()
    {
        noticeCloseTimer.Stop();
        if (isNoticeSuppressed || !NoticeButton.IsVisible)
        {
            return;
        }

        NoticePopup.IsOpen = true;
    }

    private void ScheduleNoticeClose()
    {
        noticeCloseTimer.Stop();
        noticeCloseTimer.Start();
    }

    private void CloseNotice()
    {
        noticeCloseTimer.Stop();
        NoticePopup.IsOpen = false;
    }

    private bool IsWithinNotice(DependencyObject? element)
    {
        return element is Visual visual && (NoticeButton.IsAncestorOf(visual) || NoticeFlyout.IsAncestorOf(visual));
    }

    // Every move asks again, since a scan can start while the folder is still held over home.
    private void OnFolderDragEnterOrOver(object sender, DragEventArgs e)
    {
        SetDropCoverShown(AcceptDrag(e) is not null);
    }

    // Also raised when the pointer crosses from one row to the next, where the enter that follows shows the cover again before it renders.
    private void OnFolderDragLeave(object sender, DragEventArgs e)
    {
        SetDropCoverShown(false);
    }

    private void OnFolderDrop(object sender, DragEventArgs e)
    {
        var folder = AcceptDrag(e);
        EndDrag();
        if (folder is null)
        {
            return;
        }

        ((StartViewModel)DataContext).ScanDroppedFolderCommand.Execute(folder);
    }

    // Always Copy when accepted, since a Move result would tell Explorer to delete the dropped folder.
    private string? AcceptDrag(DragEventArgs e)
    {
        var folder = AcceptableFolder(e.Data);
        e.Effects = folder is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
        return folder;
    }

    private string? AcceptableFolder(IDataObject data)
    {
        if (DataContext is not StartViewModel start)
        {
            return null;
        }

        if (!ReferenceEquals(data, dragData))
        {
            dragData = data;
            dragFolder = StartDropData.ReadFolder(data);
        }

        return dragFolder is not null && start.ScanDroppedFolderCommand.CanExecute(dragFolder) ? dragFolder : null;
    }

    private void EndDrag()
    {
        SetDropCoverShown(false);
        dragData = null;
        dragFolder = null;
    }

    private void SetDropCoverShown(bool shown)
    {
        DropCover.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }
}
