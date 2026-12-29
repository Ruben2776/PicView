using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Lets the user resize a window that has no window decorations by dragging its edges and corners. A window that cannot
/// resize, or that fills its screen, has none.
/// </summary>
public sealed class WindowEdgeResizing
{
    private const double EdgeWidth = 6;

    // How far the pointer moves with the button held before it drags and does not click
    private const double DragDistance = 3;

    private static readonly Cursor SizeWestEast = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor SizeNorthSouth = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor SizeFalling = new(StandardCursorType.TopLeftCorner);
    private static readonly Cursor SizeRising = new(StandardCursorType.TopRightCorner);

    private readonly Window _window;
    private readonly Action? _dragStarting;

    private WindowEdge? _shownEdge;

    // Takes the edge's cursor off again, back to the window's own
    private IDisposable? _shownCursor;

    // The press on an edge that has not become a drag yet
    private (WindowEdge Edge, Point Position, PointerPressedEventArgs Press)? _pressed;

    private WindowEdgeResizing(Window window, Action? dragStarting)
    {
        _window = window;
        _dragStarting = dragStarting;
        window.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerReleasedEvent, (_, _) => _pressed = null, RoutingStrategies.Tunnel);
        window.PointerExited += (_, _) => ShowEdge(null);
    }

    /// <summary>
    /// Makes <paramref name="window"/> resizable by its edges from now on. Call on the UI thread.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="dragStarting">Runs before the system takes over the drag. The drag then waits until the pointer
    /// moves, so that a click on an edge does not run it.</param>
    public static void Attach(Window window, Action? dragStarting = null) =>
        _ = new WindowEdgeResizing(window, dragStarting);

    /// <summary>
    /// The edge or corner <paramref name="point"/> is at in a window of this size, or null when it is inside.
    /// </summary>
    public static WindowEdge? EdgeAt(Point point, Size size)
    {
        var left = point.X < EdgeWidth;
        var right = point.X >= size.Width - EdgeWidth;
        var top = point.Y < EdgeWidth;
        var bottom = point.Y >= size.Height - EdgeWidth;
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

    // Events in a menu or list that opened from the window come through here too, though they are not at its edge
    private WindowEdge? EdgeUnder(PointerEventArgs e) =>
        _window is { CanResize: true, WindowState: WindowState.Normal } &&
        e.Source is Visual source && ReferenceEquals(TopLevel.GetTopLevel(source), _window)
            ? EdgeAt(e.GetPosition(_window), _window.Bounds.Size)
            : null;

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _pressed = null;
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed || EdgeUnder(e) is not { } edge)
        {
            return;
        }

        e.Handled = true;
        if (_dragStarting is null)
        {
            _window.BeginResizeDrag(edge, e);
            return;
        }

        _pressed = (edge, e.GetPosition(_window), e);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } pressed)
        {
            ShowEdge(EdgeUnder(e));
            return;
        }

        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed)
        {
            _pressed = null;
            return;
        }

        if (Point.Distance(pressed.Position, e.GetPosition(_window)) < DragDistance)
        {
            return;
        }

        _pressed = null;
        _dragStarting?.Invoke();
        _window.BeginResizeDrag(pressed.Edge, pressed.Press);
    }

    private void ShowEdge(WindowEdge? edge)
    {
        if (edge == _shownEdge)
        {
            return;
        }

        _shownEdge = edge;
        _shownCursor?.Dispose();
        // Above the window's own cursor, which comes back once this is taken off
        _shownCursor = CursorOf(edge) is { } cursor
            ? _window.SetValue(InputElement.CursorProperty, cursor, BindingPriority.Animation)
            : null;
    }

    private static Cursor? CursorOf(WindowEdge? edge) => edge switch
    {
        WindowEdge.West or WindowEdge.East => SizeWestEast,
        WindowEdge.North or WindowEdge.South => SizeNorthSouth,
        WindowEdge.NorthWest or WindowEdge.SouthEast => SizeFalling,
        WindowEdge.NorthEast or WindowEdge.SouthWest => SizeRising,
        _ => null
    };
}
