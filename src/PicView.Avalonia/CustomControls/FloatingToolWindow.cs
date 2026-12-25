using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.VisualTree;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.Interfaces;
using PicView.Core.ToolWindows;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// The window every Floating Tool Window is shown in: no title bar and no window decorations. It is moved by
/// dragging its empty background, and resized by dragging its border when the tool can resize.
/// </summary>
public sealed class FloatingToolWindow : Window, IToolWindowShell
{
    private const double ResizeBorder = 6;

    // Wayland does not let a client place its window, so the drag is left to the system there
    internal static readonly bool PlacesItself =
        !(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is not null);

    private readonly Border _frame;
    private bool _hasOpened;
    private bool _isMoving;
    private PixelVector _grabOffset;

    /// <summary>
    /// Raised while the window is dragged by its background, with the pointer's screen position.
    /// </summary>
    public event EventHandler<FloatingDragEventArgs>? DragMoved;

    /// <summary>
    /// Raised when a drag by the background ends, with the pointer's screen position.
    /// </summary>
    public event EventHandler<FloatingDragEventArgs>? DragEnded;

    /// <param name="canResize">Whether the tool can resize. Otherwise the window takes the size of its content.</param>
    public FloatingToolWindow(bool canResize)
    {
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        CanResize = canResize;
        // Until a remembered size is given, also when it can resize
        SizeToContent = SizeToContent.WidthAndHeight;

        _frame = new Border
        {
            BorderThickness = new Thickness(1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("WindowBorderColor"),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("WindowMainBackgroundColor")
        };
        Content = _frame;
        ThemeManager.ApplyBackdrop(this, _frame);

        AddHandler(PointerPressedEvent, OnPressedAtBorder, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnMovedOverBorder, RoutingStrategies.Tunnel);
        PointerPressed += OnBackgroundPressed;
        PointerMoved += OnBackgroundMoved;
        PointerReleased += OnBackgroundReleased;
    }

    public Control? ToolView
    {
        get => _frame.Child;
        set => _frame.Child = value;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // A remembered size is given before the window shows, and it keeps it instead of following its content
        if (!_hasOpened && CanResize && (change.Property == WidthProperty || change.Property == HeightProperty) &&
            change.NewValue is double size && double.IsFinite(size))
        {
            SizeToContent = SizeToContent.Manual;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _hasOpened = true;
        if (CanResize)
        {
            // From here the user sets its size
            SizeToContent = SizeToContent.Manual;
        }
    }

    // Anything the view did not use, which is its empty background
    private void OnBackgroundPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (!PlacesItself)
        {
            BeginMoveDrag(e);
            return;
        }

        // The window keeps the point it was grabbed at under the pointer
        _isMoving = true;
        _grabOffset = _frame.PointToScreen(e.GetPosition(_frame)) - Position;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnBackgroundMoved(object? sender, PointerEventArgs e)
    {
        if (!_isMoving)
        {
            return;
        }

        var pointer = _frame.PointToScreen(e.GetPosition(_frame));
        Position = pointer - _grabOffset;
        DragMoved?.Invoke(this, new FloatingDragEventArgs(pointer, SuppressesDock(e.KeyModifiers)));
    }

    private void OnBackgroundReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isMoving)
        {
            return;
        }

        _isMoving = false;
        e.Pointer.Capture(null);
        DragEnded?.Invoke(this, new FloatingDragEventArgs(_frame.PointToScreen(e.GetPosition(_frame)), SuppressesDock(e.KeyModifiers)));
    }

    /// <summary>
    /// Keeps the point at the given proportion of the window under the pointer while a torn off tool is dragged.
    /// </summary>
    public void GrabAt(double fractionX, double fractionY)
    {
        var scaling = RenderScaling;
        _grabOffset = new PixelVector(
            (int)(ToolWindowDocking.GrabOffset(fractionX, Bounds.Width) * scaling),
            (int)(ToolWindowDocking.GrabOffset(fractionY, Bounds.Height) * scaling));
    }

    /// <summary>
    /// Moves the window so the point it was grabbed at is under the screen position <paramref name="pointer"/>.
    /// </summary>
    public void Follow(PixelPoint pointer) => Position = pointer - _grabOffset;

    // Holding Ctrl, or Cmd on macOS, keeps the window floating where it is dropped
    internal static bool SuppressesDock(KeyModifiers modifiers) =>
        modifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);

    private void OnPressedAtBorder(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || EdgeAt(e.GetPosition(this)) is not { } edge)
        {
            return;
        }

        e.Handled = true;
        BeginResizeDrag(edge, e);
    }

    private void OnMovedOverBorder(object? sender, PointerEventArgs e)
    {
        if (!CanResize)
        {
            return;
        }

        Cursor = EdgeAt(e.GetPosition(this)) switch
        {
            WindowEdge.West or WindowEdge.East => new Cursor(StandardCursorType.SizeWestEast),
            WindowEdge.North or WindowEdge.South => new Cursor(StandardCursorType.SizeNorthSouth),
            WindowEdge.NorthWest or WindowEdge.SouthEast => new Cursor(StandardCursorType.TopLeftCorner),
            WindowEdge.NorthEast or WindowEdge.SouthWest => new Cursor(StandardCursorType.TopRightCorner),
            _ => Cursor.Default
        };
    }

    // The edge or corner of the window the point is at, or null when it is inside or the tool cannot resize
    private WindowEdge? EdgeAt(Point point)
    {
        if (!CanResize)
        {
            return null;
        }

        var left = point.X < ResizeBorder;
        var right = point.X >= Bounds.Width - ResizeBorder;
        var top = point.Y < ResizeBorder;
        var bottom = point.Y >= Bounds.Height - ResizeBorder;
        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => WindowEdge.NorthWest,
            (_, true, true, _) => WindowEdge.NorthEast,
            (true, _, _, true) => WindowEdge.SouthWest,
            (_, true, _, true) => WindowEdge.SouthEast,
            (true, _, _, _) => WindowEdge.West,
            (_, true, _, _) => WindowEdge.East,
            (_, _, true, _) => WindowEdge.North,
            (_, _, _, true) => WindowEdge.South,
            _ => null
        };
    }
}
