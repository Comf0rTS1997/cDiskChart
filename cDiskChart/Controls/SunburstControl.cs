using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using cDiskChart.Models;

namespace cDiskChart.Controls;

/// <summary>Draws into cached DrawingVisuals so hover redraws stay cheap on huge trees.</summary>
public sealed partial class SunburstControl : FrameworkElement
{
    public const int DefaultMaxRings = 5;

    public const int MaxSupportedRings = 12;

    private const int MinRings = 1;

    private const double DefaultDesiredSize = 400.0;

    public static readonly DependencyProperty RootProperty = DependencyProperty.Register(
        nameof(Root), typeof(FileNode), typeof(SunburstControl), new FrameworkPropertyMetadata(null, OnRootChanged));

    public static readonly DependencyProperty HoveredNodeProperty = DependencyProperty.Register(
        nameof(HoveredNode), typeof(FileNode), typeof(SunburstControl), new FrameworkPropertyMetadata(null, OnHoveredNodeChanged));

    public static readonly DependencyProperty SelectedNodeProperty = DependencyProperty.Register(
        nameof(SelectedNode), typeof(FileNode), typeof(SunburstControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnOutlineChanged));

    public static readonly DependencyProperty HighlightedNodesProperty = DependencyProperty.Register(
        nameof(HighlightedNodes), typeof(IEnumerable<FileNode>), typeof(SunburstControl), new FrameworkPropertyMetadata(null, OnHighlightedNodesChanged));

    public static readonly DependencyProperty CategoryFilterProperty = DependencyProperty.Register(
        nameof(CategoryFilter), typeof(FileCategory?), typeof(SunburstControl), new FrameworkPropertyMetadata(null, OnFilterChanged));

    public static readonly DependencyProperty SearchTextProperty = DependencyProperty.Register(
        nameof(SearchText), typeof(string), typeof(SunburstControl), new FrameworkPropertyMetadata(null, OnFilterChanged));

    public static readonly DependencyProperty MaxRingsProperty = DependencyProperty.Register(
        nameof(MaxRings), typeof(int), typeof(SunburstControl), new FrameworkPropertyMetadata(DefaultMaxRings, OnMaxRingsChanged), IsValidRingCount);

    public static readonly DependencyProperty ColorModeProperty = DependencyProperty.Register(
        nameof(ColorMode), typeof(SunburstColorMode), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstColorMode.Branch, OnPaletteChanged));

    public static readonly DependencyProperty NodeClickCommandProperty = DependencyProperty.Register(
        nameof(NodeClickCommand), typeof(ICommand), typeof(SunburstControl), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty CenterClickCommandProperty = DependencyProperty.Register(
        nameof(CenterClickCommand), typeof(ICommand), typeof(SunburstControl), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty BackgroundBrushProperty = DependencyProperty.Register(
        nameof(BackgroundBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Background, OnChromeChanged));

    public static readonly DependencyProperty CenterBrushProperty = DependencyProperty.Register(
        nameof(CenterBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Center, OnChromeChanged));

    public static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(
        nameof(LabelBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Label, OnLabelChanged));

    public static readonly DependencyProperty HoverBrushProperty = DependencyProperty.Register(
        nameof(HoverBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Hover, OnHoverBrushChanged));

    public static readonly DependencyProperty HighlightBrushProperty = DependencyProperty.Register(
        nameof(HighlightBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Highlight, OnOutlineBrushChanged));

    public static readonly DependencyProperty SelectionBrushProperty = DependencyProperty.Register(
        nameof(SelectionBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.Selection, OnOutlineBrushChanged));

    public static readonly DependencyProperty SmallItemsBrushProperty = DependencyProperty.Register(
        nameof(SmallItemsBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.SmallItems, OnPaletteChanged));

    public static readonly DependencyProperty HiddenSpaceBrushProperty = DependencyProperty.Register(
        nameof(HiddenSpaceBrush), typeof(Brush), typeof(SunburstControl), new FrameworkPropertyMetadata(SunburstBrushes.HiddenSpace, OnPaletteChanged));

    public static readonly DependencyProperty SizePrefixProperty = DependencyProperty.Register(
        nameof(SizePrefix), typeof(string), typeof(SunburstControl), new FrameworkPropertyMetadata(string.Empty, OnLabelChanged));

    /// <summary>False draws every change at once, for a preview that is replaced wholesale every second.</summary>
    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated), typeof(bool), typeof(SunburstControl), new FrameworkPropertyMetadata(true));

    /// <summary>True while the chart arrives over a preview that already showed it, so it appears settled instead of unfolding.</summary>
    public static readonly DependencyProperty SkipsOpeningUnfoldProperty = DependencyProperty.Register(
        nameof(SkipsOpeningUnfold), typeof(bool), typeof(SunburstControl), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
        typeof(SunburstControl), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.Inherits, OnLabelChanged));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
        typeof(SunburstControl), new FrameworkPropertyMetadata(SystemFonts.MessageFontSize, FrameworkPropertyMetadataOptions.Inherits, OnLabelChanged));

    private readonly VisualCollection visuals;

    private readonly DrawingVisual baseVisual = new();

    private readonly DrawingVisual outlineVisual = new();

    private readonly DrawingVisual hoverVisual = new();

    private readonly Stopwatch transitionClock = new();

    private readonly SunburstCategoryCache categoryCache = new();

    private readonly SunburstRevealGate revealGate = new();

    private readonly HashSet<FileNode> highlightedSet = new(ReferenceEqualityComparer.Instance);

    private SunburstPalette palette;

    private SunburstScene? scene;

    private SunburstTransition? transition;

    private double transitionProgress;

    private TimeSpan lastRenderingTime;

    private bool isRenderingHooked;

    private FileNode? subscribedTop;

    private bool isRebuildPending;

    private bool isCenterHovered;

    private SunburstHit pressedHit = SunburstHit.None;

    private Point pressedPoint;

    private SunburstStyle? hoverStyle;

    private Pen? highlightPen;

    private Pen? selectionPen;

    public SunburstControl()
    {
        visuals = new VisualCollection(this);
        visuals.Add(baseVisual);
        visuals.Add(outlineVisual);
        // Hover sits on top so the raised slice is never crossed by an outline drawn at its resting position.
        visuals.Add(hoverVisual);
        palette = CreatePalette();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    /// <summary>Directories only, because the host navigates by setting Root to the node.</summary>
    public event EventHandler<SunburstNodeEventArgs>? NodeClicked;

    /// <summary>Not raised for synthetic nodes, which cannot be opened or deleted.</summary>
    public event EventHandler<SunburstNodeEventArgs>? NodeContextRequested;

    /// <summary>Uses the system drag threshold so a click never turns into a drag.</summary>
    public event EventHandler<SunburstNodeEventArgs>? NodeDragStarted;

    public event EventHandler? CenterClicked;

    public FileNode? Root
    {
        get => (FileNode?)GetValue(RootProperty);
        set => SetValue(RootProperty, value);
    }

    /// <summary>Writable so a list hover bound TwoWay can highlight the matching slice.</summary>
    public FileNode? HoveredNode
    {
        get => (FileNode?)GetValue(HoveredNodeProperty);
        set => SetValue(HoveredNodeProperty, value);
    }

    public FileNode? SelectedNode
    {
        get => (FileNode?)GetValue(SelectedNodeProperty);
        set => SetValue(SelectedNodeProperty, value);
    }

    public IEnumerable<FileNode>? HighlightedNodes
    {
        get => (IEnumerable<FileNode>?)GetValue(HighlightedNodesProperty);
        set => SetValue(HighlightedNodesProperty, value);
    }

    public FileCategory? CategoryFilter
    {
        get => (FileCategory?)GetValue(CategoryFilterProperty);
        set => SetValue(CategoryFilterProperty, value);
    }

    public string? SearchText
    {
        get => (string?)GetValue(SearchTextProperty);
        set => SetValue(SearchTextProperty, value);
    }

    public int MaxRings
    {
        get => (int)GetValue(MaxRingsProperty);
        set => SetValue(MaxRingsProperty, value);
    }

    public SunburstColorMode ColorMode
    {
        get => (SunburstColorMode)GetValue(ColorModeProperty);
        set => SetValue(ColorModeProperty, value);
    }

    public ICommand? NodeClickCommand
    {
        get => (ICommand?)GetValue(NodeClickCommandProperty);
        set => SetValue(NodeClickCommandProperty, value);
    }

    public ICommand? CenterClickCommand
    {
        get => (ICommand?)GetValue(CenterClickCommandProperty);
        set => SetValue(CenterClickCommandProperty, value);
    }

    public Brush? BackgroundBrush
    {
        get => (Brush?)GetValue(BackgroundBrushProperty);
        set => SetValue(BackgroundBrushProperty, value);
    }

    public Brush? CenterBrush
    {
        get => (Brush?)GetValue(CenterBrushProperty);
        set => SetValue(CenterBrushProperty, value);
    }

    public Brush? LabelBrush
    {
        get => (Brush?)GetValue(LabelBrushProperty);
        set => SetValue(LabelBrushProperty, value);
    }

    public Brush? HoverBrush
    {
        get => (Brush?)GetValue(HoverBrushProperty);
        set => SetValue(HoverBrushProperty, value);
    }

    public Brush? HighlightBrush
    {
        get => (Brush?)GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    public Brush? SelectionBrush
    {
        get => (Brush?)GetValue(SelectionBrushProperty);
        set => SetValue(SelectionBrushProperty, value);
    }

    public Brush? SmallItemsBrush
    {
        get => (Brush?)GetValue(SmallItemsBrushProperty);
        set => SetValue(SmallItemsBrushProperty, value);
    }

    public Brush? HiddenSpaceBrush
    {
        get => (Brush?)GetValue(HiddenSpaceBrushProperty);
        set => SetValue(HiddenSpaceBrushProperty, value);
    }

    /// <summary>Put before the center size, so a host can show sizes as growth.</summary>
    public string? SizePrefix
    {
        get => (string?)GetValue(SizePrefixProperty);
        set => SetValue(SizePrefixProperty, value);
    }

    public bool IsAnimated
    {
        get => (bool)GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    public bool SkipsOpeningUnfold
    {
        get => (bool)GetValue(SkipsOpeningUnfoldProperty);
        set => SetValue(SkipsOpeningUnfoldProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    protected override int VisualChildrenCount => visuals.Count;

    protected override Visual GetVisualChild(int index)
    {
        return visuals[index];
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? DefaultDesiredSize : availableSize.Width;
        double height = double.IsInfinity(availableSize.Height) ? DefaultDesiredSize : availableSize.Height;
        return new Size(width, height);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        PlayPendingUnfold();
        RenderAll();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        RenderHover();
    }

    private static bool IsValidRingCount(object value)
    {
        return value is int rings && rings >= MinRings && rings <= MaxSupportedRings;
    }

    private static void OnRootChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        if (control.IsLoaded)
        {
            control.SubscribeTree();
        }

        control.RebuildScene(true);
    }

    private static void OnHoveredNodeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SunburstControl)d).RenderHover();
    }

    private static void OnOutlineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SunburstControl)d).RenderOutlinesAndHover();
    }

    private static void OnHighlightedNodesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        if (e.OldValue is INotifyCollectionChanged oldCollection)
        {
            CollectionChangedEventManager.RemoveHandler(oldCollection, control.OnHighlightedCollectionChanged);
        }

        // Weak subscription so a long-lived collector collection never keeps this control alive.
        if (e.NewValue is INotifyCollectionChanged newCollection)
        {
            CollectionChangedEventManager.AddHandler(newCollection, control.OnHighlightedCollectionChanged);
        }

        control.RenderOutlinesAndHover();
    }

    private static void OnFilterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SunburstControl)d).OnFilterChanged();
    }

    private static void OnMaxRingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SunburstControl)d).RebuildScene(false);
    }

    private static void OnChromeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        control.RenderBase();
        control.RenderHover();
    }

    private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SunburstControl)d).RenderHover();
    }

    private static void OnHoverBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        control.hoverStyle = null;
        control.RenderHover();
    }

    private static void OnOutlineBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        control.highlightPen = null;
        control.selectionPen = null;
        control.RenderOutlinesAndHover();
    }

    private static void OnPaletteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SunburstControl)d;
        control.StopTransition();
        control.palette = control.CreatePalette();
        control.ApplySceneStyles();
        control.RenderAll();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SubscribeTree();
        RebuildScene(true);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeTree();
        StopTransition();
        CancelMatchWalk();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (PlayPendingUnfold())
        {
            RenderAll();
        }
    }

    private void OnHighlightedCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RenderOutlinesAndHover();
    }
}
