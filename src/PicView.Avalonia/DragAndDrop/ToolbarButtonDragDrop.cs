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
    public static readonly DataFormat<string> ButtonTypeFormat =
        DataFormat.CreateInProcessFormat<string>("picview-toolbar-button");

    public static bool IsToolbarButtonDrag(DragEventArgs e) => e.DataTransfer.Formats.Contains(ButtonTypeFormat);

    public static async Task DoDragDropWithGhostAsync(Visual source, PointerEventArgs triggerEvent,
        PointerPressedEventArgs pressedEventArgs, string typeName, IDataTransfer dataTransfer)
    {
        var topLevel = TopLevel.GetTopLevel(source);
        var ghost = CreateButton(typeName);
        if (topLevel is null || ghost is null)
        {
            await DragDrop.DoDragDropAsync(pressedEventArgs, dataTransfer, DragDropEffects.Move).ConfigureAwait(true);
            return;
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

        MoveGhost(triggerEvent.GetPosition(topLevel));
        popup.IsOpen = true;

        topLevel.AddHandler(DragDrop.DragOverEvent, OnDragOver, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        try
        {
            await DragDrop.DoDragDropAsync(pressedEventArgs, dataTransfer, DragDropEffects.Move).ConfigureAwait(true);
        }
        finally
        {
            topLevel.RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
            popup.IsOpen = false;
            popup.Child = null;
            ((ISetLogicalParent)popup).SetParent(null);
        }

        return;

        void MoveGhost(Point p)
        {
            popup.HorizontalOffset = p.X - 20;
            popup.VerticalOffset = p.Y + 15;
        }

        void OnDragOver(object? sender, DragEventArgs e) => MoveGhost(e.GetPosition(topLevel));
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
        _ => null
    };
}