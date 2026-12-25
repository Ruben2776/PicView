using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Buttons;

namespace PicView.Avalonia.DragAndDrop;

public static class ToolbarButtonDragDrop
{
    /// <summary>
    /// Drags a ghost of the toolbar button <paramref name="id"/> with the pointer, inside the window only.
    /// This is not an OS drag and drop: nothing goes on the pasteboard and no other app sees it.
    /// The pointer stays captured by <paramref name="source"/> until it is released, the capture is lost or Escape is pressed.
    /// </summary>
    /// <param name="onMoved">Called on every pointer move with the element under the pointer and the pointer,
    /// relative to the top level.</param>
    /// <returns>Where the pointer was released, or null when the drag was cancelled.</returns>
    public static async Task<ToolbarButtonDrop?> DragWithGhostAsync(InputElement source, PointerEventArgs triggerEvent,
        string id, Action<IInputElement?, Point>? onMoved = null)
    {
        var topLevel = TopLevel.GetTopLevel(source);
        var ghost = ToolbarButtonFactory.Create(id);
        if (topLevel is null || ghost is null)
        {
            return null;
        }

        ghost.IsHitTestVisible = false;
        ghost.FlowDirection = source.FlowDirection;
        var popup = new Popup
        {
            Child = ghost,
            // Placed from the window's left, where the pointer's position is measured from
            FlowDirection = FlowDirection.LeftToRight,
            PlacementTarget = topLevel,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.BottomRight,
            IsLightDismissEnabled = false,
            IsHitTestVisible = false,
            Focusable = false
        };
        ((ISetLogicalParent)popup).SetParent(topLevel);

        var pointer = triggerEvent.Pointer;
        var completion = new TaskCompletionSource<ToolbarButtonDrop?>();

        MoveGhost(triggerEvent.GetPosition(topLevel));
        try
        {
            popup.IsOpen = true;
        }
        catch (InvalidOperationException)
        {
            // No popup window and no overlay layer to show the ghost in, as in a headless window: drag without it
        }

        pointer.Capture(source);

        source.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, true);
        source.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Bubble, true);
        source.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Direct, true);
        topLevel.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, true);
        try
        {
            return await completion.Task.ConfigureAwait(true);
        }
        finally
        {
            source.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
            source.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
            source.RemoveHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost);
            topLevel.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            if (Equals(pointer.Captured, source))
            {
                pointer.Capture(null);
            }

            popup.IsOpen = false;
            popup.Child = null;
            ((ISetLogicalParent)popup).SetParent(null);
        }

        void MoveGhost(Point p)
        {
            popup.HorizontalOffset = p.X - 20;
            popup.VerticalOffset = p.Y + 15;
        }

        void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (e.Pointer != pointer)
            {
                return;
            }

            var position = e.GetPosition(topLevel);
            MoveGhost(position);
            onMoved?.Invoke(topLevel.InputHitTest(position), position);
        }

        void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer != pointer)
            {
                return;
            }

            e.Handled = true;
            var position = e.GetPosition(topLevel);
            completion.TrySetResult(new ToolbarButtonDrop(topLevel.InputHitTest(position), position));
        }

        void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            if (e.Pointer == pointer)
            {
                completion.TrySetResult(null);
            }
        }

        void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
            {
                return;
            }

            e.Handled = true;
            completion.TrySetResult(null);
        }
    }
}

/// <param name="Target">The element under the pointer when it was released.</param>
/// <param name="Position">The release point, relative to the top level.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ToolbarButtonDrop(IInputElement? Target, Point Position);
