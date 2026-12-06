using System.Windows;
using System.Windows.Input;
using cDiskChart.Models;

namespace cDiskChart.Controls;

public sealed partial class SunburstControl
{
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point position = e.GetPosition(this);
        if (TryStartDrag(position, e.LeftButton))
        {
            return;
        }

        UpdateHover(position);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        pressedHit = SunburstHit.None;
        isCenterHovered = false;
        ClearValue(CursorProperty);
        bool hadHoveredNode = HoveredNode is not null;
        SetCurrentValue(HoveredNodeProperty, null);
        if (!hadHoveredNode)
        {
            RenderHover();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        pressedPoint = e.GetPosition(this);
        pressedHit = HitTestAt(pressedPoint);
        if (pressedHit.Kind == SunburstHitKind.None)
        {
            return;
        }

        // Capture keeps a fast drag off the outer ring from losing its move events.
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        pressedHit = SunburstHit.None;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        SunburstHit pressed = pressedHit;
        pressedHit = SunburstHit.None;
        ReleaseMouseCapture();
        Point position = e.GetPosition(this);
        if (pressed.Kind == SunburstHitKind.None || !pressed.IsSameTarget(HitTestAt(position)))
        {
            return;
        }

        e.Handled = true;
        if (pressed.Kind == SunburstHitKind.Center)
        {
            RaiseCenterClicked();
            return;
        }

        if (pressed.Node is { } node)
        {
            HandleNodeClick(node, position);
        }
    }

    // Left unhandled on purpose so a ContextMenu set on the control still opens.
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        Point position = e.GetPosition(this);
        SunburstHit hit = HitTestAt(position);
        FileNode? node = hit.Kind == SunburstHitKind.Center ? Root : hit.Node;
        if (node is null || node.IsSynthetic)
        {
            return;
        }

        NodeContextRequested?.Invoke(this, new SunburstNodeEventArgs(node, position));
    }

    private SunburstHit HitTestAt(Point position)
    {
        if (scene is null || transition is not null)
        {
            return SunburstHit.None;
        }

        SunburstRadii radii = CurrentRadii();
        int ring = radii.IsEmpty ? SunburstRadii.NoRing : radii.RingAt(position);
        if (ring == SunburstRadii.NoRing)
        {
            return SunburstHit.None;
        }

        if (ring == SunburstRadii.CenterRing)
        {
            return SunburstHit.Center;
        }

        SunburstArc? arc = scene.Layout.FindArc(ring, radii.AngleAt(position));
        return arc?.Node is { } node ? new SunburstHit(SunburstHitKind.Arc, node) : SunburstHit.None;
    }

    private void UpdateHover(Point position)
    {
        SunburstHit hit = HitTestAt(position);
        UpdateCursor(hit);
        bool centerHovered = hit.Kind == SunburstHitKind.Center;
        bool centerChanged = centerHovered != isCenterHovered;
        isCenterHovered = centerHovered;
        if (!ReferenceEquals(HoveredNode, hit.Node))
        {
            SetCurrentValue(HoveredNodeProperty, hit.Node);
            return;
        }

        if (centerChanged)
        {
            RenderHover();
        }
    }

    private void RefreshHoverFromMouse()
    {
        if (IsMouseOver)
        {
            UpdateHover(Mouse.GetPosition(this));
        }
    }

    private void UpdateCursor(SunburstHit hit)
    {
        bool clickable = hit.Kind == SunburstHitKind.Center
            ? Root?.Parent is not null
            : hit.Node is { IsDirectory: true, IsSynthetic: false };
        if (clickable)
        {
            Cursor = Cursors.Hand;
            return;
        }

        ClearValue(CursorProperty);
    }

    private bool TryStartDrag(Point position, MouseButtonState leftButton)
    {
        if (pressedHit.Node is not { IsSynthetic: false } node || leftButton != MouseButtonState.Pressed)
        {
            return false;
        }

        Vector moved = position - pressedPoint;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return false;
        }

        pressedHit = SunburstHit.None;
        ReleaseMouseCapture();
        NodeDragStarted?.Invoke(this, new SunburstNodeEventArgs(node, position));
        return true;
    }

    private void HandleNodeClick(FileNode node, Point position)
    {
        if (node.IsSynthetic)
        {
            return;
        }

        SetCurrentValue(SelectedNodeProperty, node);
        if (!node.IsDirectory)
        {
            return;
        }

        NodeClicked?.Invoke(this, new SunburstNodeEventArgs(node, position));
        ExecuteCommand(NodeClickCommand, node);
    }

    private void RaiseCenterClicked()
    {
        CenterClicked?.Invoke(this, EventArgs.Empty);
        ExecuteCommand(CenterClickCommand, Root);
    }

    private static void ExecuteCommand(ICommand? command, object? parameter)
    {
        if (command is null || !command.CanExecute(parameter))
        {
            return;
        }

        command.Execute(parameter);
    }
}
