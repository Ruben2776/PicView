using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.UI;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.ToolWindows;
using R3;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Holds a Main Window's content and its Docked Tool Windows, one at each side at most, the whole height of the window
/// beside the content. A Docked Tool Window that can resize has a splitter at its inner side; one that cannot takes
/// the width of its content.
/// </summary>
/// <remarks>
/// Left and right are the screen's in every language, so the dock is laid out left to right. The content and the tools
/// inside it follow the interface (ADR-0060).
/// </remarks>
public sealed class ToolWindowDock : Panel
{
    /// <summary>
    /// The least width a Docked Tool Window that can resize takes.
    /// </summary>
    public const double MinimumDockedSize = 120;

    // The width a dragged splitter leaves the content
    private const double MinimumContentSize = 100;
    private const double SplitterThickness = 4;

    /// <summary>
    /// The line along a Docked Tool Window's inner side, between it and the content. Part of the room it takes.
    /// </summary>
    public const double EdgeLineThickness = 1;

    // The strip across the top of a Docked Tool Window that a drag starts on, and the distance it moves to tear off. The
    // strip is part of the tool's height, so it adds nothing to the width the tool takes
    private const double HandleThickness = 12;
    private const double TearOffDistance = 20;
    private const int GripDots = 5;
    // Grab room on either side of the grip
    private const double HandleSidePadding = 16;

    private readonly Dictionary<ToolWindowEdge, Slot> _slots = [];
    private readonly HashSet<ToolWindowEdge> _takenEdges = [];
    private readonly ReactiveProperty<double> _reservedWidth = new(0);
    private readonly ReactiveProperty<double> _leastWidth = new(0);
    private readonly Border _preview;
    private double _previewExtent;
    private Slot? _tearing;
    private bool _tornOff;
    private PixelPoint _pressedAt;
    private PixelPoint _pointer;

    public ToolWindowDock()
    {
        FlowDirection = FlowDirection.LeftToRight;
        var fill = new Border
        {
            Opacity = 0.3,
            [!Border.BackgroundProperty] = new DynamicResourceExtension("SecondaryAccentColor")
        };
        _preview = new Border
        {
            Child = fill,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            IsVisible = false,
            Opacity = 0.7,
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("AccentColor")
        };
        // Not content: it is arranged over the room a tool would take, and drawn above the tools
        Children.Add(_preview);
        PointerMoved += OnTearOffMoved;
        PointerReleased += OnTearOffReleased;
        PointerCaptureLost += OnTearOffCaptureLost;
    }

    protected override void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        base.ChildrenChanged(sender, e);
        foreach (var child in e.NewItems?.OfType<Control>() ?? [])
        {
            // A slot is the dock's own, with its splitter at its inner side
            if (child is not Slot && !ReferenceEquals(child, _preview))
            {
                FollowInterface(child);
            }
        }
    }

    private static void FollowInterface(Control control) =>
        control[!FlowDirectionProperty] = new DynamicResourceExtension(InterfaceDirection.ResourceKey);

    /// <summary>
    /// Whether each Docked Tool Window has a Drag Handle, which tears it off its edge. Set before a tool is docked.
    /// Off where the platform places a Floating window itself, which is not possible on Wayland.
    /// </summary>
    public bool ShowsHandles { get; set; } = WindowFunctions.PlacesWindows;

    /// <summary>
    /// Raised when a drag on a Drag Handle moves far enough to tear its Docked Tool Window off its edge.
    /// </summary>
    public event EventHandler<TearOffEventArgs>? TearOffStarted;

    /// <summary>
    /// Raised while a torn off tool is dragged, with the pointer's screen position.
    /// </summary>
    public event EventHandler<FloatingDragEventArgs>? TearOffMoved;

    /// <summary>
    /// Raised when the drag of a torn off tool ends, with the pointer's screen position.
    /// </summary>
    public event EventHandler<FloatingDragEventArgs>? TearOffEnded;

    /// <summary>
    /// The width the Docked Tool Windows take from the content. Published on the UI thread.
    /// </summary>
    public ReadOnlyReactiveProperty<double> ReservedWidth => _reservedWidth;

    /// <summary>
    /// The least width the dock needs while a tool with a <see cref="DockedWidth"/> is docked: its minimum, what the
    /// other side takes and the content's least room, so the Main Window cannot narrow the tool below its minimum. 0
    /// when no such tool is docked. Published on the UI thread.
    /// </summary>
    public ReadOnlyReactiveProperty<double> LeastDockWidth => _leastWidth;

    /// <summary>
    /// The width the content uses to show its image when its width is not limited, or NaN when it is not known. Beside
    /// it, a tool with a <see cref="DockedWidth"/> takes the window's Unused Space. See <see cref="SetUnusedSpace"/>.
    /// </summary>
    public double ImageUsedWidth { get; private set; } = double.NaN;

    /// <summary>
    /// Beside an AutoFit window, the screen's Unused Space: the work area's width beyond the window AutoFit would size
    /// without any docked tool, or NaN when the window does not follow its image. See <see cref="SetUnusedSpace"/>.
    /// </summary>
    public double UnusedScreenWidth { get; private set; } = double.NaN;

    /// <summary>
    /// Sets what a tool with a <see cref="DockedWidth"/> takes its width from, and gives it that width now, so a Fit
    /// made right after reads the width the tools will take from <see cref="ReservedWidth"/>. Call on the UI thread.
    /// </summary>
    /// <param name="imageUsedWidth">The <see cref="ImageUsedWidth"/>: in a window that keeps its size, the tool takes
    /// what the window has beyond it, down to its minimum.</param>
    /// <param name="unusedScreenWidth">The <see cref="UnusedScreenWidth"/>: beside an AutoFit window, the tool takes it,
    /// less what the other side takes, between its minimum and <see cref="DockedWidth.AutoFitMaximum"/>, and the window
    /// grows by it. Wins over <paramref name="imageUsedWidth"/>.</param>
    /// <remarks>With neither known, the tool takes its preferred width, and gives it up first as the window narrows.
    /// </remarks>
    public void SetUnusedSpace(double imageUsedWidth, double unusedScreenWidth)
    {
        if (imageUsedWidth.Equals(ImageUsedWidth) && unusedScreenWidth.Equals(UnusedScreenWidth))
        {
            return;
        }

        ImageUsedWidth = imageUsedWidth;
        UnusedScreenWidth = unusedScreenWidth;
        // Before the dock's first layout its width is not known, and its measure works the widths out
        if (Bounds.Width > 0 && UpdateFixedExtents(Bounds.Width))
        {
            PublishReserved();
        }

        InvalidateMeasure();
    }

    /// <summary>
    /// The width the Docked Tool Windows took when the content was last laid out. Until the next layout, the content's
    /// width is short of what it will be by <see cref="ReservedWidth"/> less this.
    /// </summary>
    public double LaidOutReservedWidth { get; private set; }

    /// <summary>
    /// The sides that hold a Tool Window.
    /// </summary>
    public IReadOnlySet<ToolWindowEdge> TakenEdges => _takenEdges;

    /// <summary>
    /// The side <paramref name="view"/> is docked at, or null when it is not docked here.
    /// </summary>
    public ToolWindowEdge? EdgeOf(Control view)
    {
        foreach (var (edge, slot) in _slots)
        {
            if (ReferenceEquals(slot.View, view))
            {
                return edge;
            }
        }

        return null;
    }

    /// <summary>
    /// The Docked Tool Window's view that <paramref name="visual"/> is in, or null when it is in none.
    /// </summary>
    public Control? DockedViewContaining(Visual? visual)
    {
        if (visual is null || _slots.Count is 0)
        {
            return null;
        }

        foreach (var ancestor in visual.GetSelfAndVisualAncestors())
        {
            if (ancestor is Slot slot && ReferenceEquals(slot.Parent, this))
            {
                return slot.View;
            }
        }

        return null;
    }

    /// <summary>
    /// The width the Tool Window at <paramref name="edge"/> takes, or 0 when the side is free.
    /// </summary>
    public double ExtentAt(ToolWindowEdge edge) => _slots.TryGetValue(edge, out var slot) ? slot.Extent : 0;

    /// <summary>
    /// Docks <paramref name="view"/> at <paramref name="edge"/>. Call on the UI thread.
    /// </summary>
    /// <param name="size">The remembered width it takes, or null to take what its content asks for. Not used when it
    /// cannot resize.</param>
    /// <param name="canResize">Whether a splitter sets its width. Otherwise it takes the width of its content.</param>
    /// <param name="fixedWidth">The widths it takes instead, with no splitter: the Unused Space beside the image, see
    /// <see cref="ImageUsedWidth"/>. Wins over <paramref name="canResize"/>.</param>
    /// <returns>False when the side holds another Tool Window, and nothing was docked.</returns>
    public bool Dock(Control view, ToolWindowEdge edge, double? size, bool canResize, DockedWidth? fixedWidth = null)
    {
        canResize &= fixedWidth is null;
        if (!ToolWindowDocking.CanDockTo(edge, _takenEdges, EdgeOf(view)))
        {
            return false;
        }

        if (EdgeOf(view) is { } current)
        {
            if (current == edge)
            {
                return true;
            }

            // It keeps the size it has
            size = canResize && _slots[current].CanResize ? _slots[current].Extent : size;
            Remove(current);
        }

        var slot = new Slot(this, view, edge, canResize) { FixedWidth = fixedWidth };
        _slots[edge] = slot;
        _takenEdges.Add(edge);
        // After the content, so a tool is drawn over anything the content lets out of its bounds
        Children.Add(slot);

        // Its size is known before the next layout, so the window is fitted once. Before the dock's first layout
        // its room is not known, and the tool is measured free
        slot.Measure(Bounds.Width > 0 && Bounds.Height > 0 ? ContentSizedAvailable(Bounds.Size) : Size.Infinity);
        var asked = slot.DesiredSize.Width;
        if (fixedWidth is { } fixedExtent)
        {
            slot.WidthAtExtent = Bounds.Width > 0 ? Bounds.Width : double.NaN;
            slot.Extent = ShrinkFirstExtent(edge, fixedExtent, 0, double.NaN, slot.WidthAtExtent);
        }
        else
        {
            slot.Extent = canResize
                ? ToolWindowDocking.ReservedExtent(size is > 0 ? size.Value : asked, MinimumDockedSize, MaximumExtent(edge))
                : asked;
        }

        InvalidateMeasure();
        PublishReserved();
        return true;
    }

    /// <summary>
    /// Takes <paramref name="view"/> out of the side it is docked at, so it can be shown elsewhere.
    /// </summary>
    /// <returns>The width it took, to remember, when it could resize; else null.</returns>
    public double? Undock(Control view)
    {
        if (EdgeOf(view) is not { } edge)
        {
            return null;
        }

        var slot = _slots[edge];
        Remove(edge);
        InvalidateMeasure();
        PublishReserved();
        return slot.CanResize ? slot.Extent : null;
    }

    /// <summary>
    /// The width <paramref name="view"/> would take docked at <paramref name="edge"/>, sized as <see cref="Dock"/> sizes
    /// it. It measures the view as it is now, so the caller applies the docked look before asking.
    /// </summary>
    public double DockedExtentFor(Control view, ToolWindowEdge edge, double? size, bool canResize,
        DockedWidth? fixedWidth = null)
    {
        var known = Bounds.Width > 0 && Bounds.Height > 0;
        if (fixedWidth is { } fixedExtent)
        {
            return ShrinkFirstExtent(edge, fixedExtent, 0, double.NaN, known ? Bounds.Width : double.PositiveInfinity);
        }

        view.Measure(known ? ContentSizedAvailable(Bounds.Size) : Size.Infinity);
        var width = view.DesiredSize.Width;
        if (!canResize)
        {
            // Held to the width it would be given, as the measure holds it
            return known
                ? ContentSizedExtent(edge, width + EdgeLineThickness, LeastWidth(view, width) + EdgeLineThickness,
                    Bounds.Width)
                : width + EdgeLineThickness;
        }

        var asked = width + EdgeLineThickness + SplitterThickness;
        return ToolWindowDocking.ReservedExtent(size is > 0 ? size.Value : asked, MinimumDockedSize, MaximumExtent(edge));
    }

    /// <summary>
    /// Shows the Dock Preview over the room a tool <paramref name="extent"/> wide would take at <paramref name="edge"/>.
    /// It is drawn over the content and the Docked Tool Windows. Call on the UI thread.
    /// </summary>
    public void ShowPreview(ToolWindowEdge edge, double extent)
    {
        PreviewEdge = edge;
        _previewExtent = extent;
        _preview.IsVisible = true;
        if (Children.Count > 0 && !ReferenceEquals(Children[^1], _preview))
        {
            Children.Remove(_preview);
            Children.Add(_preview);
        }

        InvalidateMeasure();
        InvalidateArrange();
    }

    /// <summary>
    /// Hides the Dock Preview. Call on the UI thread.
    /// </summary>
    public void HidePreview()
    {
        PreviewEdge = null;
        _preview.IsVisible = false;
        InvalidateArrange();
    }

    /// <summary>
    /// The edge the Dock Preview is shown at, or null when it is hidden.
    /// </summary>
    public ToolWindowEdge? PreviewEdge { get; private set; }

    /// <summary>
    /// Where the Dock Preview is drawn, once laid out.
    /// </summary>
    public Rect PreviewBounds => PreviewEdge is null ? default : _preview.Bounds;

    // A press on a Drag Handle starts a drag, which tears the tool off once it has moved far enough
    private void BeginTearOff(Slot slot, PointerPressedEventArgs e)
    {
        _tearing = slot;
        _tornOff = false;
        _pressedAt = this.PointToScreen(e.GetPosition(this));
        _pointer = _pressedAt;
    }

    private void OnTearOffMoved(object? sender, PointerEventArgs e)
    {
        if (_tearing is not { } slot)
        {
            return;
        }

        _pointer = this.PointToScreen(e.GetPosition(this));
        if (_tornOff)
        {
            TearOffMoved?.Invoke(this, new FloatingDragEventArgs(_pointer, FloatingToolWindow.SuppressesDock(e.KeyModifiers)));
            return;
        }

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var dx = (_pointer.X - _pressedAt.X) / scaling;
        var dy = (_pointer.Y - _pressedAt.Y) / scaling;
        if (!ToolWindowDocking.TearsOff(dx, dy, TearOffDistance))
        {
            return;
        }

        _tornOff = true;
        // Taken over here, since the handle goes with its slot when the tool leaves the edge
        e.Pointer.Capture(this);
        var grabbed = e.GetPosition(slot);
        var size = slot.Bounds.Size;
        TearOffStarted?.Invoke(this, new TearOffEventArgs(slot.View, _pointer,
            size.Width > 0 ? grabbed.X / size.Width : 0, size.Height > 0 ? grabbed.Y / size.Height : 0));
    }

    private void OnTearOffReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_tearing is null)
        {
            return;
        }

        var torn = _tornOff;
        _pointer = this.PointToScreen(e.GetPosition(this));
        e.Pointer.Capture(null);
        EndTearOff();
        if (torn)
        {
            TearOffEnded?.Invoke(this, new FloatingDragEventArgs(_pointer, FloatingToolWindow.SuppressesDock(e.KeyModifiers)));
        }
    }

    // The capture moves from the handle to the dock once torn off, so only losing it from the dock ends that drag
    private void OnTearOffCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_tearing is null || _tornOff && e.Source is not ToolWindowDock)
        {
            return;
        }

        var torn = _tornOff;
        EndTearOff();
        if (torn)
        {
            TearOffEnded?.Invoke(this, new FloatingDragEventArgs(_pointer, false));
        }
    }

    private void EndTearOff()
    {
        _tearing = null;
        _tornOff = false;
    }

    private void Remove(ToolWindowEdge edge)
    {
        var slot = _slots[edge];
        _slots.Remove(edge);
        _takenEdges.Remove(edge);
        slot.Release();
        Children.Remove(slot);
    }

    private void SetExtent(Slot slot, double extent)
    {
        extent = ToolWindowDocking.ReservedExtent(extent, MinimumDockedSize, MaximumExtent(slot.Edge));
        if (extent.Equals(slot.Extent))
        {
            return;
        }

        slot.Extent = extent;
        InvalidateMeasure();
        PublishReserved();
    }

    // What is left of the width once the content and the other side keep theirs. Unlimited before the first layout
    private double MaximumExtent(ToolWindowEdge edge) =>
        Bounds.Width > 0 ? Bounds.Width - ExtentAt(Opposite(edge)) - MinimumContentSize : double.PositiveInfinity;

    private static ToolWindowEdge Opposite(ToolWindowEdge edge) =>
        edge is ToolWindowEdge.Left ? ToolWindowEdge.Right : ToolWindowEdge.Left;

    // The strip at the side, the whole height
    private static Rect EdgeRect(ToolWindowEdge edge, double extent, Size size) =>
        new(edge is ToolWindowEdge.Left ? 0 : Math.Max(0, size.Width - extent), 0, extent, size.Height);

    private void PublishReserved()
    {
        _reservedWidth.Value = ExtentAt(ToolWindowEdge.Left) + ExtentAt(ToolWindowEdge.Right);

        var hasFixedWidth = false;
        var least = MinimumContentSize;
        foreach (var slot in _slots.Values)
        {
            if (slot.FixedWidth is { } fixedWidth)
            {
                hasFixedWidth = true;
                least += fixedWidth.Minimum + EdgeLineThickness;
            }
            else
            {
                least += slot.Extent;
            }
        }

        _leastWidth.Value = hasFixedWidth ? least : 0;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A tool with a fixed width follows the window's width and the Unused Space. A tool that cannot resize takes
        // what its content asks for, which may change as it is used
        var contentSized = UpdateFixedExtents(availableSize.Width);
        foreach (var slot in _slots.Values)
        {
            if (slot.CanResize || slot.FixedWidth is not null)
            {
                continue;
            }

            slot.Measure(ContentSizedAvailable(availableSize));
            var asked = slot.DesiredSize.Width;
            var viewWidth = slot.View.DesiredSize.Width;
            // The slot's own lines on top of what the view needs
            var least = LeastWidth(slot.View, viewWidth) + asked - viewWidth;
            // It leaves the content its least room, and is measured at the width it is given below
            var extent = ContentSizedExtent(slot.Edge, asked, least, availableSize.Width);
            if (extent.Equals(slot.Extent))
            {
                continue;
            }

            slot.Extent = extent;
            contentSized = true;
        }

        if (contentSized)
        {
            PublishReserved();
        }

        var tools = ExtentAt(ToolWindowEdge.Left) + ExtentAt(ToolWindowEdge.Right);
        var contentAvailable = availableSize.WithWidth(Math.Max(0, availableSize.Width - tools));
        var content = default(Size);
        foreach (var child in Children)
        {
            if (ReferenceEquals(child, _preview))
            {
                child.Measure(Size.Infinity);
                continue;
            }

            if (child is Slot)
            {
                continue;
            }

            child.Measure(contentAvailable);
            content = new Size(Math.Max(content.Width, child.DesiredSize.Width),
                Math.Max(content.Height, child.DesiredSize.Height));
        }

        // A window that follows its content gives no height, so the tools take the content's: a tool never makes the
        // window taller than the image does
        var height = double.IsFinite(availableSize.Height) ? availableSize.Height : content.Height;
        foreach (var slot in _slots.Values)
        {
            // A tool that cannot resize is left free in its width, so it asks again when its content grows. Held to
            // less than it asks for, it is measured at that, so it lays out to fit it
            var width = slot.CanResize || slot.FixedWidth is not null || slot.Extent < slot.DesiredSize.Width
                ? slot.Extent
                : double.PositiveInfinity;
            slot.Measure(new Size(width, height));
        }

        return new Size(content.Width + tools, content.Height);
    }

    // A tool that cannot resize is free in its width, and has the dock's height
    private static Size ContentSizedAvailable(Size available) => new(double.PositiveInfinity, available.Height);

    // Works out the width of each tool with a fixed width at the dock's width. Whether any changed
    private bool UpdateFixedExtents(double width)
    {
        var changed = false;
        foreach (var slot in _slots.Values)
        {
            if (slot.FixedWidth is not { } fixedWidth)
            {
                continue;
            }

            var extent = ShrinkFirstExtent(slot.Edge, fixedWidth, slot.Extent, slot.WidthAtExtent, width);
            slot.WidthAtExtent = width;
            if (!extent.Equals(slot.Extent))
            {
                slot.Extent = extent;
                changed = true;
            }
        }

        return changed;
    }

    // The width a tool that cannot resize takes out of what it asks for: the content keeps its least room, and the
    // tool narrows with the window down to the least it fits in. What it asks for when the dock's width is free, as in
    // a window that follows its content
    private double ContentSizedExtent(ToolWindowEdge edge, double asked, double least, double width) =>
        ToolWindowDocking.ContentSizedExtent(asked, least, width, ExtentAt(Opposite(edge)), MinimumContentSize);

    // The width a tool with a fixed width takes, its edge line included: the screen's Unused Space beside an AutoFit
    // window, the window's Unused Space when the image's width is known, else its preferred width, given up first as
    // the dock's width goes from previousWidth to width
    private double ShrinkFirstExtent(ToolWindowEdge edge, DockedWidth fixedWidth, double current, double previousWidth,
        double width) =>
        double.IsFinite(UnusedScreenWidth)
            ? ToolWindowDocking.UnusedScreenExtent(UnusedScreenWidth - ExtentAt(Opposite(edge)),
                fixedWidth.Minimum + EdgeLineThickness, fixedWidth.AutoFitMaximum + EdgeLineThickness)
            : double.IsFinite(width) && double.IsFinite(ImageUsedWidth)
            ? ToolWindowDocking.UnusedSpaceExtent(width, ImageUsedWidth, fixedWidth.Minimum + EdgeLineThickness,
                ExtentAt(Opposite(edge)), MinimumContentSize)
            : ToolWindowDocking.ShrinkFirstExtent(current, previousWidth, width,
                fixedWidth.Preferred + EdgeLineThickness, fixedWidth.Minimum + EdgeLineThickness,
                ExtentAt(Opposite(edge)), MinimumContentSize);

    // The least width a tool at a side fits in, once measured free: what an Adaptive View's compact layout needs.
    // Any other view keeps the width it asks for
    private static double LeastWidth(Control view, double asked) =>
        view is AdaptiveView adaptive ? Math.Min(adaptive.CompactWidth, asked) : asked;

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = ExtentAt(ToolWindowEdge.Left);
        LaidOutReservedWidth = left + ExtentAt(ToolWindowEdge.Right);
        var contentWidth = Math.Max(0, finalSize.Width - LaidOutReservedWidth);
        foreach (var child in Children)
        {
            if (ReferenceEquals(child, _preview))
            {
                child.Arrange(PreviewEdge is { } previewEdge ? EdgeRect(previewEdge, _previewExtent, finalSize) : default);
                continue;
            }

            child.Arrange(child is Slot slot
                ? EdgeRect(slot.Edge, slot.Extent, finalSize)
                : new Rect(left, 0, contentWidth, finalSize.Height));
        }

        return finalSize;
    }

    /// <summary>
    /// One side's Tool Window: its view, and the splitter at its inner side when it can resize.
    /// </summary>
    private sealed class Slot : DockPanel
    {
        private readonly ToolWindowDock _dock;
        private readonly Panel _content;
        private readonly Border? _handle;
        private readonly Border? _splitter;
        private PixelPoint _dragStart;
        private double _extentAtDragStart;
        private bool _isDragging;

        public Slot(ToolWindowDock dock, Control view, ToolWindowEdge edge, bool canResize)
        {
            _dock = dock;
            View = view;
            Edge = edge;
            CanResize = canResize;
            ClipToBounds = true;
            this[!BackgroundProperty] = new DynamicResourceExtension("WindowMainBackgroundColor");

            // First, so it is outermost on the inner side, at the content's edge
            var edgeLine = new Border
            {
                [!Border.BorderBrushProperty] = new DynamicResourceExtension("ToolWindowButtonBorderColor"),
                BorderThickness = edge is ToolWindowEdge.Left
                    ? new Thickness(0, 0, EdgeLineThickness, 0)
                    : new Thickness(EdgeLineThickness, 0, 0, 0)
            };
            SetDock(edgeLine, InnerSide(edge));
            Children.Add(edgeLine);

            if (canResize)
            {
                _splitter = new Border
                {
                    Width = SplitterThickness,
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.SizeWestEast)
                };

                SetDock(_splitter, InnerSide(edge));
                _splitter.PointerPressed += OnSplitterPressed;
                _splitter.PointerMoved += OnSplitterMoved;
                _splitter.PointerReleased += OnSplitterReleased;
                _splitter.PointerCaptureLost += (_, _) => _isDragging = false;
                Children.Add(_splitter);
            }

            // The view fills the slot; the handle lies over its top, so the view's scrollbar reaches the top
            _content = new Panel();
            FollowInterface(_content);
            _content.Children.Add(view);
            if (dock.ShowsHandles)
            {
                _handle = new Border
                {
                    Height = HandleThickness,
                    // Only as wide as the grip with room to grab it, so a scrollbar at either side stays usable
                    Padding = new Thickness(HandleSidePadding, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.SizeAll),
                    Child = CreateGrip(),
                    Margin = new Thickness(0, 3, 0, 1)
                };
                _handle.PointerPressed += OnHandlePressed;
                _content.Children.Add(_handle);
            }

            Children.Add(_content);
        }

        public Control View { get; }
        public ToolWindowEdge Edge { get; }
        public bool CanResize { get; }

        /// The width the slot takes, its edge line and splitter included
        public double Extent { get; set; }

        /// The width it takes instead of a splitter's or its content's, when it gives up its width before the image does
        public DockedWidth? FixedWidth { get; init; }

        /// The dock's width when <see cref="Extent"/> was last worked out for a <see cref="FixedWidth"/>
        public double WidthAtExtent { get; set; } = double.NaN;

        /// Lets go of the view, so it can be shown elsewhere
        public void Release() => _content.Children.Remove(View);

        // The side that faces the content
        private static Dock InnerSide(ToolWindowEdge edge) =>
            edge is ToolWindowEdge.Left ? global::Avalonia.Controls.Dock.Right : global::Avalonia.Controls.Dock.Left;

        private static StackPanel CreateGrip()
        {
            var grip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (var i = 0; i < GripDots; i++)
            {
                var dot = new Ellipse
                {
                    Width = 4, Height = 4,
                    [!Shape.FillProperty] = new DynamicResourceExtension("WindowBorderColor")
                };
                grip.Children.Add(dot);
            }

            return grip;
        }

        private void OnHandlePressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _dock.BeginTearOff(this, e);
            e.Pointer.Capture(_handle);
            e.Handled = true;
        }

        private void OnSplitterPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _isDragging = true;
            // In screen pixels, since the slot moves under the pointer as the window follows its new size
            _dragStart = this.PointToScreen(e.GetPosition(this));
            _extentAtDragStart = Extent;
            e.Pointer.Capture(_splitter);
            e.Handled = true;
        }

        private void OnSplitterMoved(object? sender, PointerEventArgs e)
        {
            if (!_isDragging)
            {
                return;
            }

            var now = this.PointToScreen(e.GetPosition(this));
            var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var delta = (Edge is ToolWindowEdge.Left ? now.X - _dragStart.X : _dragStart.X - now.X) / scaling;
            _dock.SetExtent(this, _extentAtDragStart + delta);
            e.Handled = true;
        }

        private void OnSplitterReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (!_isDragging)
            {
                return;
            }

            _isDragging = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }
}
