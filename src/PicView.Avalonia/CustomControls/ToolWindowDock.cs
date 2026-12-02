using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Core.ToolWindows;
using R3;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Holds a Main Window's content and its Docked Tool Windows, one at each edge at most. The Tool Windows at the top
/// and bottom span the whole width, and those at the left and right sit between them, beside the content. A Docked
/// Tool Window that can resize has a splitter at its inner side; one that cannot takes the size of its content.
/// </summary>
public sealed class ToolWindowDock : Panel
{
    /// <summary>
    /// The least room a Docked Tool Window that can resize takes along the axis away from its edge.
    /// </summary>
    public const double MinimumDockedSize = 120;

    // The room a dragged splitter leaves the content
    private const double MinimumContentSize = 100;
    private const double SplitterThickness = 4;

    /// <summary>
    /// The line along a Docked Tool Window's inner side, between it and the content. Part of the room it takes.
    /// </summary>
    public const double EdgeLineThickness = 1;

    // The strip across the top of a Docked Tool Window that a drag starts on, and the distance it moves to tear off
    private const double HandleThickness = 12;
    private const double TearOffDistance = 20;
    private const int GripDots = 5;

    private readonly Dictionary<ToolWindowEdge, Slot> _slots = [];
    private readonly HashSet<ToolWindowEdge> _takenEdges = [];
    private readonly ReactiveProperty<Size> _reserved = new(default);
    private readonly Border _preview;
    private double _previewExtent;
    private Slot? _tearing;
    private bool _tornOff;
    private PixelPoint _pressedAt;
    private PixelPoint _pointer;

    public ToolWindowDock()
    {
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

    /// <summary>
    /// Whether each Docked Tool Window has a Drag Handle, which tears it off its edge. Set before a tool is docked.
    /// Off where the platform places a Floating window itself, which is not possible on Wayland.
    /// </summary>
    public bool ShowsHandles { get; set; } = FloatingToolWindow.PlacesItself;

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
    /// The room the Docked Tool Windows take from the content: the width of those at the left and right, and the
    /// height of those at the top and bottom. Published on the UI thread.
    /// </summary>
    public ReadOnlyReactiveProperty<Size> Reserved => _reserved;

    /// <summary>
    /// The edges that hold a Tool Window.
    /// </summary>
    public IReadOnlySet<ToolWindowEdge> TakenEdges => _takenEdges;

    /// <summary>
    /// The edge <paramref name="view"/> is docked at, or null when it is not docked here.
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
    /// The room the Tool Window at <paramref name="edge"/> takes along the axis away from it, or 0 when the edge is
    /// free.
    /// </summary>
    public double ExtentAt(ToolWindowEdge edge) => _slots.TryGetValue(edge, out var slot) ? slot.Extent : 0;

    /// <summary>
    /// Docks <paramref name="view"/> at <paramref name="edge"/>. Call on the UI thread.
    /// </summary>
    /// <param name="size">The remembered room it takes along the axis away from the edge, or null to take what its
    /// content asks for. Not used when it cannot resize.</param>
    /// <param name="canResize">Whether a splitter sets its size. Otherwise it takes the size of its content.</param>
    /// <returns>False when the edge holds another Tool Window, and nothing was docked.</returns>
    public bool Dock(Control view, ToolWindowEdge edge, double? size, bool canResize)
    {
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
            size = canResize && _slots[current].CanResize ? _slots[current].Extent - _slots[current].HandleExtent : size;
            Remove(current);
        }

        var slot = new Slot(this, view, edge, canResize);
        _slots[edge] = slot;
        _takenEdges.Add(edge);
        // After the content, so a tool is drawn over anything the content lets out of its bounds
        Children.Add(slot);

        // Its size is known before the next layout, so the window is fitted once. Before the dock's first layout
        // its room is not known, and the tool is measured free
        slot.Measure(Bounds.Width > 0 && Bounds.Height > 0 ? ContentSizedAvailable(slot.IsAtSide, Bounds.Size) : Size.Infinity);
        var asked = slot.DesiredAlongAxis;
        slot.Extent = canResize
            ? ToolWindowDocking.ReservedExtent(size is > 0 ? size.Value + slot.HandleExtent : asked, MinimumDockedSize,
                MaximumExtent(edge))
            : asked;
        InvalidateMeasure();
        PublishReserved();
        return true;
    }

    /// <summary>
    /// Takes <paramref name="view"/> out of the edge it is docked at, so it can be shown elsewhere.
    /// </summary>
    /// <returns>The room it took, to remember, when it could resize; else null.</returns>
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
        return slot.CanResize ? slot.Extent - slot.HandleExtent : null;
    }

    /// <summary>
    /// The room <paramref name="view"/> would take docked at <paramref name="edge"/>, sized as <see cref="Dock"/> sizes it.
    /// It measures the view as it is now, so the caller applies the docked look before asking.
    /// </summary>
    public double DockedExtentFor(Control view, ToolWindowEdge edge, double? size, bool canResize)
    {
        var atSide = edge is ToolWindowEdge.Left or ToolWindowEdge.Right;
        view.Measure(Bounds.Width > 0 && Bounds.Height > 0 ? ContentSizedAvailable(atSide, Bounds.Size) : Size.Infinity);
        var along = atSide ? view.DesiredSize.Width : view.DesiredSize.Height;
        var handle = HandleExtentAt(edge);
        if (!canResize)
        {
            // Held to the room it would be given, as the measure holds it
            var extras = EdgeLineThickness + handle;
            if (Bounds.Width <= 0 || Bounds.Height <= 0)
            {
                return along + extras;
            }

            var least = atSide ? LeastWidth(view, along) + extras : along + extras;
            return ContentSizedExtent(edge, along + extras, least, Bounds.Size);
        }

        var asked = along + EdgeLineThickness + SplitterThickness + handle;
        return ToolWindowDocking.ReservedExtent(size is > 0 ? size.Value + handle : asked, MinimumDockedSize,
            MaximumExtent(edge));
    }

    /// <summary>
    /// Shows the Dock Preview over the room a tool would take at <paramref name="edge"/>, with <paramref name="extent"/>
    /// along the axis away from it. It is drawn over the content and the Docked Tool Windows. Call on the UI thread.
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

    // The room a Drag Handle adds along the axis away from its edge: the handle is a strip across the top, which is the
    // height of a tool at the top and bottom only
    private double HandleExtentAt(ToolWindowEdge edge) =>
        ShowsHandles && edge is (ToolWindowEdge.Top or ToolWindowEdge.Bottom) ? HandleThickness : 0;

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

    // What is left along the slot's axis once the content keeps its least room. Unlimited before the first layout
    private double MaximumExtent(ToolWindowEdge edge)
    {
        var (length, opposite) = edge switch
        {
            ToolWindowEdge.Left => (Bounds.Width, ExtentAt(ToolWindowEdge.Right)),
            ToolWindowEdge.Right => (Bounds.Width, ExtentAt(ToolWindowEdge.Left)),
            ToolWindowEdge.Top => (Bounds.Height, ExtentAt(ToolWindowEdge.Bottom)),
            _ => (Bounds.Height, ExtentAt(ToolWindowEdge.Top))
        };
        return length > 0 ? length - opposite - MinimumContentSize : double.PositiveInfinity;
    }

    // The room along the edge's side: the strip at the edge, between the tools at the top and bottom where it is a side
    private Rect EdgeRect(ToolWindowEdge edge, double extent, Size size)
    {
        var top = ExtentAt(ToolWindowEdge.Top);
        var bottom = ExtentAt(ToolWindowEdge.Bottom);
        var rowHeight = Math.Max(0, size.Height - top - bottom);
        return edge switch
        {
            ToolWindowEdge.Left => new Rect(0, top, extent, rowHeight),
            ToolWindowEdge.Right => new Rect(Math.Max(0, size.Width - extent), top, extent, rowHeight),
            ToolWindowEdge.Top => new Rect(0, 0, size.Width, extent),
            _ => new Rect(0, Math.Max(0, size.Height - extent), size.Width, extent)
        };
    }

    private void PublishReserved()
    {
        _reserved.Value = new Size(ExtentAt(ToolWindowEdge.Left) + ExtentAt(ToolWindowEdge.Right),
            ExtentAt(ToolWindowEdge.Top) + ExtentAt(ToolWindowEdge.Bottom));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A tool that cannot resize takes what its content asks for, which may change as it is used. The top and
        // bottom go first, since the sides take the height they leave
        var contentSized = false;
        foreach (var atSide in (ReadOnlySpan<bool>)[false, true])
        {
            foreach (var slot in _slots.Values)
            {
                if (slot.CanResize || slot.IsAtSide != atSide)
                {
                    continue;
                }

                slot.Measure(ContentSizedAvailable(slot.IsAtSide, availableSize));
                var asked = slot.DesiredAlongAxis;
                var least = slot.IsAtSide ? LeastWidth(slot.View, slot.View.DesiredSize.Width) + asked - slot.View.DesiredSize.Width : asked;
                // It leaves the content its least room, and is measured at the room it is given below
                var extent = ContentSizedExtent(slot.Edge, asked, least, availableSize);
                if (extent.Equals(slot.Extent))
                {
                    continue;
                }

                slot.Extent = extent;
                contentSized = true;
            }
        }

        if (contentSized)
        {
            PublishReserved();
        }

        var left = ExtentAt(ToolWindowEdge.Left);
        var top = ExtentAt(ToolWindowEdge.Top);
        var right = ExtentAt(ToolWindowEdge.Right);
        var bottom = ExtentAt(ToolWindowEdge.Bottom);

        var contentAvailable = new Size(Math.Max(0, availableSize.Width - left - right),
            Math.Max(0, availableSize.Height - top - bottom));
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

        // A window that follows its content gives no size, so the tools take the content's: a tool never makes the
        // window larger across its edge than the image does
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : content.Width + left + right;
        var rowHeight = double.IsFinite(availableSize.Height)
            ? Math.Max(0, availableSize.Height - top - bottom)
            : content.Height;
        foreach (var slot in _slots.Values)
        {
            // A tool that cannot resize is left free along its axis, so it asks again when its content grows. Held
            // to less than it asks for, it is measured at that, so it lays out to fit it
            var along = slot.CanResize || slot.Extent < slot.DesiredAlongAxis ? slot.Extent : double.PositiveInfinity;
            slot.Measure(slot.IsAtSide ? new Size(along, rowHeight) : new Size(width, along));
        }

        return new Size(content.Width + left + right, content.Height + top + bottom);
    }

    // A tool that cannot resize is free along its axis, and has the room across its edge the dock has: the whole
    // width at the top and bottom, and the height those leave at the sides. Free as well when the dock is free
    private Size ContentSizedAvailable(bool atSide, Size available)
    {
        if (!atSide)
        {
            return new Size(available.Width, double.PositiveInfinity);
        }

        var height = double.IsFinite(available.Height)
            ? Math.Max(0, available.Height - ExtentAt(ToolWindowEdge.Top) - ExtentAt(ToolWindowEdge.Bottom))
            : double.PositiveInfinity;
        return new Size(double.PositiveInfinity, height);
    }

    // The room a tool that cannot resize takes out of what it asks for: the content keeps its least room, and at a
    // side the tool narrows with the window down to the least it fits in. What it asks for when the dock is free
    // along the edge's axis, as in a window that follows its content
    private double ContentSizedExtent(ToolWindowEdge edge, double asked, double least, Size available)
    {
        var (length, opposite) = edge switch
        {
            ToolWindowEdge.Left => (available.Width, ExtentAt(ToolWindowEdge.Right)),
            ToolWindowEdge.Right => (available.Width, ExtentAt(ToolWindowEdge.Left)),
            ToolWindowEdge.Top => (available.Height, ExtentAt(ToolWindowEdge.Bottom)),
            _ => (available.Height, ExtentAt(ToolWindowEdge.Top))
        };
        return ToolWindowDocking.ContentSizedExtent(asked, least, length, opposite, MinimumContentSize,
            atSide: edge is ToolWindowEdge.Left or ToolWindowEdge.Right);
    }

    // The least width a tool at a side fits in, once measured free: what an Adaptive View's compact layout needs.
    // Any other view keeps the width it asks for
    private static double LeastWidth(Control view, double asked) =>
        view is AdaptiveView adaptive ? Math.Min(adaptive.CompactWidth, asked) : asked;

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = ExtentAt(ToolWindowEdge.Left);
        var top = ExtentAt(ToolWindowEdge.Top);
        var right = ExtentAt(ToolWindowEdge.Right);
        var bottom = ExtentAt(ToolWindowEdge.Bottom);
        var rowHeight = Math.Max(0, finalSize.Height - top - bottom);
        var contentWidth = Math.Max(0, finalSize.Width - left - right);

        foreach (var child in Children)
        {
            if (ReferenceEquals(child, _preview))
            {
                child.Arrange(PreviewEdge is { } previewEdge ? EdgeRect(previewEdge, _previewExtent, finalSize) : default);
                continue;
            }

            if (child is not Slot slot)
            {
                child.Arrange(new Rect(left, top, contentWidth, rowHeight));
                continue;
            }

            slot.Arrange(EdgeRect(slot.Edge, slot.Extent, finalSize));
        }

        return finalSize;
    }

    /// <summary>
    /// One edge's Tool Window: its view, and the splitter at its inner side when it can resize.
    /// </summary>
    private sealed class Slot : DockPanel
    {
        private readonly ToolWindowDock _dock;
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
            HandleExtent = dock.HandleExtentAt(edge);

            // First, so it is outermost on the inner side, at the content's edge
            var edgeLine = new Border();
            edgeLine[!Border.BorderBrushProperty] = new DynamicResourceExtension("ToolWindowButtonBorderColor");
            edgeLine.BorderThickness = edge switch
            {
                ToolWindowEdge.Left => new Thickness(0, 0, EdgeLineThickness, 0),
                ToolWindowEdge.Right => new Thickness(EdgeLineThickness, 0, 0, 0),
                ToolWindowEdge.Top => new Thickness(0, 0, 0, EdgeLineThickness),
                _ => new Thickness(0, EdgeLineThickness, 0, 0)
            };
            SetDock(edgeLine, InnerSide(edge));
            Children.Add(edgeLine);

            if (dock.ShowsHandles)
            {
                _handle = new Border
                {
                    Height = HandleThickness,
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.SizeAll),
                    Child = CreateGrip()
                };
                SetDock(_handle, global::Avalonia.Controls.Dock.Top);
                _handle.PointerPressed += OnHandlePressed;
                Children.Add(_handle);
            }

            if (canResize)
            {
                _splitter = new Border
                {
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(IsAtSide ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth)
                };
                if (IsAtSide)
                {
                    _splitter.Width = SplitterThickness;
                }
                else
                {
                    _splitter.Height = SplitterThickness;
                }

                SetDock(_splitter, InnerSide(edge));
                _splitter.PointerPressed += OnSplitterPressed;
                _splitter.PointerMoved += OnSplitterMoved;
                _splitter.PointerReleased += OnSplitterReleased;
                _splitter.PointerCaptureLost += (_, _) => _isDragging = false;
                Children.Add(_splitter);
            }

            Children.Add(view);
        }

        public Control View { get; }
        public ToolWindowEdge Edge { get; }
        public bool CanResize { get; }

        /// The room the slot takes along the axis away from its edge, splitter included
        public double Extent { get; set; }

        /// The part of the extent the Drag Handle takes, which is not part of the room a tool remembers
        public double HandleExtent { get; }

        public bool IsAtSide => Edge is ToolWindowEdge.Left or ToolWindowEdge.Right;

        public double DesiredAlongAxis => IsAtSide ? DesiredSize.Width : DesiredSize.Height;

        /// Lets go of the view, so it can be shown elsewhere
        public void Release() => Children.Remove(View);

        // The side that faces the content
        private static Dock InnerSide(ToolWindowEdge edge) => edge switch
        {
            ToolWindowEdge.Left => global::Avalonia.Controls.Dock.Right,
            ToolWindowEdge.Right => global::Avalonia.Controls.Dock.Left,
            ToolWindowEdge.Top => global::Avalonia.Controls.Dock.Bottom,
            _ => global::Avalonia.Controls.Dock.Top
        };

        private static StackPanel CreateGrip()
        {
            var grip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (var i = 0; i < GripDots; i++)
            {
                var dot = new Ellipse
                {
                    Width = 3, Height = 3,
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
            var delta = Edge switch
            {
                ToolWindowEdge.Left => now.X - _dragStart.X,
                ToolWindowEdge.Right => _dragStart.X - now.X,
                ToolWindowEdge.Top => now.Y - _dragStart.Y,
                _ => _dragStart.Y - now.Y
            } / scaling;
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
