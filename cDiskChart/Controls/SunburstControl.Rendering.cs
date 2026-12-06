using System.Globalization;
using System.Windows;
using System.Windows.Media;
using cDiskChart.Models;
using cDiskChart.Services;

namespace cDiskChart.Controls;

public sealed partial class SunburstControl
{
    private const double RaiseOffset = 4.0;

    private const double OutlineThickness = 2.0;

    private const double MinLabelWidth = 8.0;

    private const double SizeFontScale = 1.6;

    private const double ShareFontScale = 0.85;

    private const double SecondaryLabelOpacity = 0.7;

    private const string ShareFormat = "P1";

    private const double FullProgress = 1.0;

    private SunburstRadii CurrentRadii()
    {
        return SunburstRadii.FromSize(RenderSize, MaxRings);
    }

    private SunburstPalette CreatePalette()
    {
        return new SunburstPalette(
            SmallItemsBrush ?? SunburstBrushes.SmallItems,
            HiddenSpaceBrush ?? SunburstBrushes.HiddenSpace);
    }

    private SunburstFilter CurrentFilter()
    {
        return new SunburstFilter(CategoryFilter, SearchText);
    }

    private SunburstScene CreateScene(FileNode root)
    {
        var created = new SunburstScene(SunburstLayout.Build(root, MaxRings));
        created.ApplyStyles(palette, CurrentStyleContext());
        return created;
    }

    private SunburstStyleContext CurrentStyleContext()
    {
        SunburstFilter filter = CurrentFilter();
        return new SunburstStyleContext(filter, matchTracker.ForStyling(filter, Root), ColorMode, categoryCache);
    }

    // Layout only happens here: on Root, MaxRings, subtree or load changes, never on hover.
    private void RebuildScene(bool animate)
    {
        if (!IsLoaded)
        {
            return;
        }

        SunburstScene? previous = scene;
        SunburstTransition? interrupted = transition;
        double interruptedEase = SunburstTransition.Ease(transitionProgress);
        FileNode? root = Root;
        RefreshMatches();
        scene = root is null ? null : CreateScene(root);
        bool previousWasShown = revealGate.OnSceneBuilt(scene is not null, IsOnScreen());
        isCenterHovered = false;
        pressedHit = SunburstHit.None;
        SetCurrentValue(HoveredNodeProperty, null);
        StopTransition();
        if (scene is not null && animate && CanAnimate() && (previousWasShown || !SkipsOpeningUnfold))
        {
            BeginTransition(CreateTransition(previousWasShown ? previous : null, scene, interrupted, interruptedEase));
        }

        RenderAll();
    }

    // An interrupted animation hands over its current frame, so a quick second click never jumps.
    private static SunburstTransition CreateTransition(SunburstScene? previous, SunburstScene next, SunburstTransition? interrupted, double interruptedEase)
    {
        return interrupted is null
            ? SunburstTransition.Create(previous, next)
            : interrupted.Redirect(next, interruptedEase);
    }

    private void ApplySceneStyles()
    {
        scene?.ApplyStyles(palette, CurrentStyleContext());
    }

    private bool CanAnimate()
    {
        return IsAnimated && IsOnScreen() && SystemParameters.ClientAreaAnimation;
    }

    private bool IsOnScreen()
    {
        return IsVisible && !CurrentRadii().IsEmpty;
    }

    // A host that reveals the chart late still gets the opening unfold; the gate records the reveal before any skip, so it unfolds at most once.
    private bool PlayPendingUnfold()
    {
        if (scene is not { } current || !revealGate.OnScreenChanged(IsOnScreen()) || !SystemParameters.ClientAreaAnimation || !IsAnimated || SkipsOpeningUnfold)
        {
            return false;
        }

        BeginTransition(SunburstTransition.Create(null, current));
        return true;
    }

    private void BeginTransition(SunburstTransition next)
    {
        transition = next;
        transitionProgress = 0.0;
        transitionClock.Restart();
        if (!isRenderingHooked)
        {
            CompositionTarget.Rendering += OnRendering;
            isRenderingHooked = true;
        }
    }

    private void StopTransition()
    {
        transition = null;
        transitionClock.Reset();
        if (!isRenderingHooked)
        {
            return;
        }

        CompositionTarget.Rendering -= OnRendering;
        isRenderingHooked = false;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        // Rendering can fire more than once per frame; redraw only when the frame time advances.
        if (e is RenderingEventArgs args)
        {
            if (args.RenderingTime == lastRenderingTime)
            {
                return;
            }

            lastRenderingTime = args.RenderingTime;
        }

        if (transition is null)
        {
            StopTransition();
            return;
        }

        transitionProgress = Math.Min(FullProgress, transitionClock.Elapsed.TotalMilliseconds / SunburstTransition.DurationMilliseconds);
        if (transitionProgress < FullProgress)
        {
            RenderBase();
            return;
        }

        StopTransition();
        RenderAll();
        RefreshHoverFromMouse();
    }

    private void RenderAll()
    {
        RenderBase();
        RenderOutlines();
        RenderHover();
    }

    private void RenderBase()
    {
        using (DrawingContext context = baseVisual.RenderOpen())
        {
            context.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize));
            SunburstRadii radii = CurrentRadii();
            if (radii.IsEmpty)
            {
                return;
            }

            DrawCenterDisc(context, radii, CenterBrush);
            DrawScenes(context, radii);
        }
    }

    private void DrawScenes(DrawingContext context, SunburstRadii radii)
    {
        if (scene is null)
        {
            return;
        }

        if (transition is null)
        {
            SunburstRenderer.DrawScene(context, scene, SunburstFrame.Identity, SunburstViewport.Full, radii, palette);
            return;
        }

        double eased = SunburstTransition.Ease(transitionProgress);
        if (transition.Lingering is { } lingering)
        {
            DrawTrack(context, lingering, eased, transition.LingeringOpacity(eased), radii);
        }

        if (transition.Outgoing is { } outgoing)
        {
            DrawTrack(context, outgoing, eased, transition.OutgoingOpacity(eased), radii);
        }

        DrawTrack(context, transition.Incoming, eased, transition.IncomingOpacity(eased), radii);
    }

    private void DrawTrack(DrawingContext context, SunburstTrack track, double eased, double opacity, SunburstRadii radii)
    {
        context.PushOpacity(opacity);
        SunburstRenderer.DrawScene(context, track.Scene, track.Frame, track.ViewAt(eased), radii, palette);
        context.Pop();
    }

    private void RenderHover()
    {
        using (DrawingContext context = hoverVisual.RenderOpen())
        {
            SunburstRadii radii = CurrentRadii();
            if (radii.IsEmpty || scene is null)
            {
                return;
            }

            if (transition is null)
            {
                DrawCenterHover(context, radii);
                DrawHoveredArc(context, radii, scene);
            }

            DrawCenterLabel(context, radii);
        }
    }

    private void DrawCenterHover(DrawingContext context, SunburstRadii radii)
    {
        if (isCenterHovered && Root?.Parent is not null)
        {
            DrawCenterDisc(context, radii, HoverBrush);
        }
    }

    private void DrawHoveredArc(DrawingContext context, SunburstRadii radii, SunburstScene current)
    {
        FileNode? node = HoveredNode;
        if (node is null)
        {
            return;
        }

        SunburstArc? arc = current.Layout.FindArc(node);
        // Blank space is still named by the center label, but gets no raised slice or outline.
        if (arc is null || arc.IsBlank || !SunburstRenderer.TryProject(arc, radii, out SunburstSector sector))
        {
            return;
        }

        // Hovered slices show their undimmed colour so filtered-out items stay readable.
        SunburstStyle fill = palette[current.GetStyleId(palette, arc, false)];
        hoverStyle ??= SunburstPalette.CreateStyle(HoverBrush ?? SunburstBrushes.Hover);
        SunburstSector raised = sector.Raise(RaiseOffset);
        SunburstRenderer.DrawEmphasized(context, radii.Center, raised, fill, hoverStyle);
        DrawRaisedOutlines(context, radii.Center, node, raised);
    }

    // The raised slice covers its resting outline, so the outline is redrawn on the raised shape.
    private void DrawRaisedOutlines(DrawingContext context, Point center, FileNode node, SunburstSector raised)
    {
        if (highlightedSet.Contains(node))
        {
            context.DrawGeometry(null, GetHighlightPen(), SunburstRenderer.CreateOutline(center, raised));
        }

        if (ReferenceEquals(node, SelectedNode))
        {
            context.DrawGeometry(null, GetSelectionPen(), SunburstRenderer.CreateOutline(center, raised));
        }
    }

    private void DrawCenterLabel(DrawingContext context, SunburstRadii radii)
    {
        FileNode? root = Root;
        FileNode? node = transition is null ? HoveredNode ?? root : root;
        if (root is null || node is null || radii.CenterRadius * SunburstLabelFit.MaxWidthRatio < MinLabelWidth)
        {
            return;
        }

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double sizeFontSize = FontSize * SizeFontScale;
        FormattedText title = CreateLabel(DisplayName(node), FontWeights.Normal, FontSize, pixelsPerDip);
        FormattedText size = CreateLabel(string.Concat(SizePrefix, SizeFormatter.Format(Math.Max(0L, node.Size))), FontWeights.SemiBold, sizeFontSize, pixelsPerDip);
        FormattedText? share = CreateShareLabel(node, root, pixelsPerDip);
        SunburstLabelLine? shareLine = share is null ? null : Measure(share, FontSize * ShareFontScale);
        SunburstLabelPlan? plan = SunburstLabelFit.Fit(radii.CenterRadius, Measure(title, FontSize), Measure(size, sizeFontSize), shareLine);
        if (plan is null)
        {
            return;
        }

        if (plan.Title is { } titleSlot)
        {
            DrawLabelLine(context, radii.Center, title, titleSlot, TextTrimming.CharacterEllipsis);
        }

        DrawLabelLine(context, radii.Center, size, plan.Size, TextTrimming.None);
        if (share is null || plan.Share is not { } shareSlot)
        {
            return;
        }

        context.PushOpacity(SecondaryLabelOpacity);
        DrawLabelLine(context, radii.Center, share, shareSlot, TextTrimming.None);
        context.Pop();
    }

    private FormattedText? CreateShareLabel(FileNode node, FileNode root, double pixelsPerDip)
    {
        if (ReferenceEquals(node, root) || root.Size <= 0)
        {
            return null;
        }

        string percent = ((double)node.Size / root.Size).ToString(ShareFormat, CultureInfo.CurrentCulture);
        return CreateLabel(percent, FontWeights.Normal, FontSize * ShareFontScale, pixelsPerDip);
    }

    private FormattedText CreateLabel(string text, FontWeight weight, double emSize, double pixelsPerDip)
    {
        var typeface = new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal);
        var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection, typeface, emSize, LabelBrush ?? SunburstBrushes.Label, pixelsPerDip);
        label.MaxLineCount = 1;
        label.TextAlignment = TextAlignment.Center;
        return label;
    }

    // Measured before any width limit is set, so Width is the natural one-line width.
    private static SunburstLabelLine Measure(FormattedText label, double emSize)
    {
        return new SunburstLabelLine(label.Width, label.Height, emSize);
    }

    private static void DrawLabelLine(DrawingContext context, Point center, FormattedText label, SunburstLabelSlot slot, TextTrimming trimming)
    {
        label.SetFontSize(slot.FontSize);
        // Untrimmed lines get at least their natural width, so a rounding miss can never wrap or cut them.
        double width = trimming == TextTrimming.None ? Math.Max(slot.Width, label.Width) : slot.Width;
        label.MaxTextWidth = width;
        label.Trimming = trimming;
        context.DrawText(label, new Point(center.X - (width / 2.0), center.Y + slot.Top));
    }

    private static string DisplayName(FileNode node)
    {
        return string.IsNullOrEmpty(node.Name) ? node.FullPath : node.Name;
    }

    private static void DrawCenterDisc(DrawingContext context, SunburstRadii radii, Brush? brush)
    {
        double radius = Math.Max(0.0, radii.CenterRadius - (SunburstRenderer.GapWidth / 2.0));
        context.DrawEllipse(brush, null, radii.Center, radius, radius);
    }

    private void RenderOutlines()
    {
        RefreshHighlightedSet();
        using (DrawingContext context = outlineVisual.RenderOpen())
        {
            SunburstRadii radii = CurrentRadii();
            if (scene is null || transition is not null || radii.IsEmpty)
            {
                return;
            }

            DrawOutline(context, scene.Layout, highlightedSet, GetHighlightPen(), radii);
            FileNode? selected = SelectedNode;
            if (selected is not null)
            {
                DrawOutline(context, scene.Layout, [selected], GetSelectionPen(), radii);
            }
        }
    }

    // Hover also outlines the raised slice, so it must follow any highlight or selection change.
    private void RenderOutlinesAndHover()
    {
        RenderOutlines();
        RenderHover();
    }

    private void RefreshHighlightedSet()
    {
        highlightedSet.Clear();
        IEnumerable<FileNode>? nodes = HighlightedNodes;
        if (nodes is not null)
        {
            highlightedSet.UnionWith(nodes);
        }
    }

    private Pen GetHighlightPen()
    {
        highlightPen ??= CreateOutlinePen(HighlightBrush ?? SunburstBrushes.Highlight, DashStyles.Dash);
        return highlightPen;
    }

    private Pen GetSelectionPen()
    {
        selectionPen ??= CreateOutlinePen(SelectionBrush ?? SunburstBrushes.Selection, DashStyles.Solid);
        return selectionPen;
    }

    private static void DrawOutline(DrawingContext context, SunburstLayout layout, IEnumerable<FileNode> nodes, Pen pen, SunburstRadii radii)
    {
        StreamGeometry geometry = SunburstRenderer.CreateOutline(layout, nodes, radii);
        if (!geometry.IsEmpty())
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }

    private static Pen CreateOutlinePen(Brush brush, DashStyle dashStyle)
    {
        var pen = new Pen(brush, OutlineThickness);
        pen.LineJoin = PenLineJoin.Round;
        pen.DashStyle = dashStyle;
        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        return pen;
    }
}
