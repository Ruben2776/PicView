using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Buttons;

namespace PicView.Avalonia.DragAndDrop;

public static class ToolbarButtonDragDrop
{
    /// <summary>
    /// Drags a ghost of the toolbar button <paramref name="typeName"/> with the pointer, inside the window only.
    /// This is not an OS drag and drop: nothing goes on the pasteboard and no other app sees it.
    /// The pointer stays captured by <paramref name="source"/> until it is released, the capture is lost or Escape is pressed.
    /// </summary>
    /// <returns>Where the pointer was released, or null when the drag was cancelled.</returns>
    public static async Task<ToolbarButtonDrop?> DragWithGhostAsync(InputElement source, PointerEventArgs triggerEvent,
        string typeName)
    {
        var topLevel = TopLevel.GetTopLevel(source);
        var ghost = CreateButton(typeName);
        if (topLevel is null || ghost is null)
        {
            return null;
        }

        ghost.IsHitTestVisible = false;
        var popup = new Popup
        {
            Child = ghost,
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
        popup.IsOpen = true;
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
            if (e.Pointer == pointer)
            {
                MoveGhost(e.GetPosition(topLevel));
            }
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

    public static IconButton? CreateButton(string typeName) => typeName switch
    {
        nameof(OpenToolbarButton) => new OpenToolbarButton(),
        nameof(ZoomOutToolbarButton) => new ZoomOutToolbarButton(),
        nameof(ZoomInToolbarButton) => new ZoomInToolbarButton(),
        nameof(ResetZoomToolbarButton) => new ResetZoomToolbarButton(),
        nameof(PreviousToolbarButton) => new PreviousToolbarButton(),
        nameof(NextToolbarButton) => new NextToolbarButton(),
        nameof(RotateLeftToolbarButton) => new RotateLeftToolbarButton(),
        nameof(RotateRightToolbarButton) => new RotateRightToolbarButton(),
        nameof(FlipToolbarButton) => new FlipToolbarButton(),
        nameof(SettingsToolbarButton) => new SettingsToolbarButton(),
        nameof(GoogleMapsToolbarButton) => new GoogleMapsToolbarButton(),
        nameof(BingMapsToolbarButton) => new BingMapsToolbarButton(),
        nameof(PrintToolbarButton) => new PrintToolbarButton(),
        nameof(FirstToolbarButton) => new FirstToolbarButton(),
        nameof(LastToolbarButton) => new LastToolbarButton(),
        nameof(GalleryToolbarButton) => new GalleryToolbarButton(),
        nameof(ImageInfoToolbarButton) => new ImageInfoToolbarButton(),
        nameof(BatchToolbarButton) => new BatchToolbarButton(),
        nameof(ResizeToolbarButton) => new ResizeToolbarButton(),
        nameof(CompareToolbarButton) => new CompareToolbarButton(),
        nameof(EffectsToolbarButton) => new EffectsToolbarButton(),
        nameof(CopyImageToolbarButton) => new CopyImageToolbarButton(),
        nameof(DuplicateFileToolbarButton) => new DuplicateFileToolbarButton(),
        nameof(CopyFileToolbarButton) => new CopyFileToolbarButton(),
        nameof(ShowInFolderToolbarButton) => new ShowInFolderToolbarButton(),
        nameof(SmallPreviousToolbarButton) => new SmallPreviousToolbarButton(),
        nameof(SmallNextToolbarButton) => new SmallNextToolbarButton(),
        nameof(SmallLastToolbarButton) => new SmallLastToolbarButton(),
        nameof(SmallFirstToolbarButton) => new SmallFirstToolbarButton(),
        _ => null
    };
}

/// <param name="Target">The element under the pointer when it was released.</param>
/// <param name="Position">The release point, relative to the top level.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ToolbarButtonDrop(IInputElement? Target, Point Position);
