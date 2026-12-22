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
using PicView.Core.Config;
using PicView.Core.Localization;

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
        var ghost = CreateButton(id);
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

    /// <summary>
    /// Creates the toolbar button saved as <paramref name="id"/>, one of <see cref="ToolbarButtonIds"/>.
    /// </summary>
    /// <returns>Null when the id is not known, such as one of a button that was removed.</returns>
    public static Button? CreateButton(string id) => id switch
    {
        ToolbarButtonIds.Open => new OpenToolbarButton(),
        ToolbarButtonIds.ZoomOut => new ZoomOutToolbarButton(),
        ToolbarButtonIds.ZoomIn => new ZoomInToolbarButton(),
        ToolbarButtonIds.ResetZoom => new ResetZoomToolbarButton(),
        ToolbarButtonIds.OneToOne => new OneToOneToolbarButton(),
        ToolbarButtonIds.Zoom => new ZoomToolbarButton(),
        ToolbarButtonIds.Previous => new PreviousToolbarButton(),
        ToolbarButtonIds.Next => new NextToolbarButton(),
        ToolbarButtonIds.SmallPrevious => new SmallPreviousToolbarButton(),
        ToolbarButtonIds.SmallNext => new SmallNextToolbarButton(),
        ToolbarButtonIds.Previous10 => new Previous10ToolbarButton(),
        ToolbarButtonIds.Next10 => new Next10ToolbarButton(),
        ToolbarButtonIds.Previous100 => new Previous100ToolbarButton(),
        ToolbarButtonIds.Next100 => new Next100ToolbarButton(),
        ToolbarButtonIds.First => new FirstToolbarButton(),
        ToolbarButtonIds.Last => new LastToolbarButton(),
        ToolbarButtonIds.PreviousArchive => new PreviousArchiveToolbarButton(),
        ToolbarButtonIds.NextArchive => new NextArchiveToolbarButton(),
        ToolbarButtonIds.RotateLeft => new RotateLeftToolbarButton(),
        ToolbarButtonIds.RotateRight => new RotateRightToolbarButton(),
        ToolbarButtonIds.Flip => new FlipToolbarButton(),
        ToolbarButtonIds.Settings => new SettingsToolbarButton(),
        ToolbarButtonIds.GoogleMaps => new GoogleMapsToolbarButton(),
        ToolbarButtonIds.BingMaps => new BingMapsToolbarButton(),
        ToolbarButtonIds.Print => new PrintToolbarButton(),
        ToolbarButtonIds.TopMost => new TopMostToolbarButton(),
        ToolbarButtonIds.AutoFit => new AutoFitToolbarButton(),
        ToolbarButtonIds.Looping => new LoopingToolbarButton(),
        ToolbarButtonIds.Scroll => new ScrollToolbarButton(),
        ToolbarButtonIds.SideBySide => new SideBySideToolbarButton(),
        ToolbarButtonIds.Gallery => new GalleryToolbarButton(),
        ToolbarButtonIds.ImageInfo => new ImageInfoToolbarButton(),
        ToolbarButtonIds.Resize => new ResizeToolbarButton(),
        ToolbarButtonIds.Batch => new BatchToolbarButton(),
        ToolbarButtonIds.Crop => new CropToolbarButton(),
        ToolbarButtonIds.Compare => new CompareToolbarButton(),
        ToolbarButtonIds.Effects => new EffectsToolbarButton(),
        ToolbarButtonIds.CopyFile => new CopyFileToolbarButton(),
        ToolbarButtonIds.CopyImage => new CopyImageToolbarButton(),
        ToolbarButtonIds.DuplicateFile => new DuplicateFileToolbarButton(),
        ToolbarButtonIds.ShowInFolder => new ShowInFolderToolbarButton(),
        ToolbarButtonIds.Recycle => new RecycleToolbarButton(),
        ToolbarButtonIds.DeletePermanently => new DeletePermanentlyToolbarButton(),
        ToolbarButtonIds.Save => new SaveToolbarButton(),
        ToolbarButtonIds.SaveAs => new SaveAsToolbarButton(),
        ToolbarButtonIds.SaveAsPdf => new SaveAsPdfToolbarButton(),
        ToolbarButtonIds.Panorama => new PanoramaToolbarButton(),
        ToolbarButtonIds.Divider => new DividerToolbarButton(),
        _ => null
    };

    /// <summary>
    /// The label the toolbar button picker shows under the button saved as <paramref name="id"/>, and its tooltip,
    /// in the current language.
    /// </summary>
    public static (string Label, string? ToolTip) GetLabel(string id)
    {
        var t = TranslationManager.Translation;
        var label = id switch
        {
            ToolbarButtonIds.Open => t.Open,
            ToolbarButtonIds.ZoomOut => t.ZoomOut,
            ToolbarButtonIds.ZoomIn => t.ZoomIn,
            ToolbarButtonIds.ResetZoom => t.ResetZoom,
            ToolbarButtonIds.OneToOne => $"{t.Zoom ?? "Zoom"} 100%",
            ToolbarButtonIds.Zoom => t.Zoom,
            ToolbarButtonIds.Previous or ToolbarButtonIds.SmallPrevious => t.PrevImage,
            ToolbarButtonIds.Next or ToolbarButtonIds.SmallNext => t.NextImage,
            ToolbarButtonIds.Previous10 => t.GoBackBy10Images,
            ToolbarButtonIds.Next10 => t.AdvanceBy10Images,
            ToolbarButtonIds.Previous100 => t.GoBackBy100Images,
            ToolbarButtonIds.Next100 => t.AdvanceBy100Images,
            ToolbarButtonIds.First => t.FirstImage,
            ToolbarButtonIds.Last => t.LastImage,
            ToolbarButtonIds.PreviousArchive => t.PrevArchive,
            ToolbarButtonIds.NextArchive => t.NextArchive,
            ToolbarButtonIds.RotateLeft => t.RotateLeft,
            ToolbarButtonIds.RotateRight => t.RotateRight,
            ToolbarButtonIds.Flip => t.Flip,
            ToolbarButtonIds.Settings => t.Settings,
            ToolbarButtonIds.GoogleMaps => t.OpenInGoogleMaps,
            ToolbarButtonIds.BingMaps => t.OpenInBingMaps,
            ToolbarButtonIds.Print => t.Print,
            ToolbarButtonIds.TopMost => t.StayTopMost,
            ToolbarButtonIds.AutoFit => t.AutoFitWindow,
            ToolbarButtonIds.Looping => t.Looping,
            ToolbarButtonIds.Scroll => t.ToggleScroll,
            ToolbarButtonIds.SideBySide => t.SideBySide,
            ToolbarButtonIds.Gallery => t.ShowImageGallery,
            ToolbarButtonIds.ImageInfo => t.ImageInfo,
            ToolbarButtonIds.Resize => t.ResizeImage,
            ToolbarButtonIds.Batch => t.BatchResize,
            ToolbarButtonIds.Crop => t.Crop,
            ToolbarButtonIds.Compare => t.Comparison,
            ToolbarButtonIds.Effects => t.Effects,
            ToolbarButtonIds.CopyFile => t.CopyFile,
            ToolbarButtonIds.CopyImage => t.CopyImage,
            ToolbarButtonIds.DuplicateFile => t.DuplicateFile,
            ToolbarButtonIds.ShowInFolder => t.ShowInFolder,
            ToolbarButtonIds.Recycle => t.DeleteFile,
            ToolbarButtonIds.DeletePermanently => t.PermanentlyDelete,
            ToolbarButtonIds.Save => t.Save,
            ToolbarButtonIds.SaveAs => t.SaveAs,
            ToolbarButtonIds.SaveAsPdf => t.SaveAsPdf,
            ToolbarButtonIds.Panorama => t.Panorama,
            ToolbarButtonIds.Divider => t.Divider,
            _ => null
        };
        var toolTip = id switch
        {
            ToolbarButtonIds.Settings => t.ShowAllSettingsWindow,
            ToolbarButtonIds.Divider => t.DividerHint,
            _ => null
        };
        return (label ?? string.Empty, toolTip);
    }

    /// <summary>
    /// The <see cref="ToolbarButtonIds"/> id that <paramref name="button"/> is saved by.
    /// </summary>
    /// <returns>Null when the control is not a toolbar button.</returns>
    public static string? GetId(Control? button) => button switch
    {
        OpenToolbarButton => ToolbarButtonIds.Open,
        ZoomOutToolbarButton => ToolbarButtonIds.ZoomOut,
        ZoomInToolbarButton => ToolbarButtonIds.ZoomIn,
        ResetZoomToolbarButton => ToolbarButtonIds.ResetZoom,
        OneToOneToolbarButton => ToolbarButtonIds.OneToOne,
        ZoomToolbarButton => ToolbarButtonIds.Zoom,
        PreviousToolbarButton => ToolbarButtonIds.Previous,
        NextToolbarButton => ToolbarButtonIds.Next,
        SmallPreviousToolbarButton => ToolbarButtonIds.SmallPrevious,
        SmallNextToolbarButton => ToolbarButtonIds.SmallNext,
        Previous10ToolbarButton => ToolbarButtonIds.Previous10,
        Next10ToolbarButton => ToolbarButtonIds.Next10,
        Previous100ToolbarButton => ToolbarButtonIds.Previous100,
        Next100ToolbarButton => ToolbarButtonIds.Next100,
        FirstToolbarButton => ToolbarButtonIds.First,
        LastToolbarButton => ToolbarButtonIds.Last,
        PreviousArchiveToolbarButton => ToolbarButtonIds.PreviousArchive,
        NextArchiveToolbarButton => ToolbarButtonIds.NextArchive,
        RotateLeftToolbarButton => ToolbarButtonIds.RotateLeft,
        RotateRightToolbarButton => ToolbarButtonIds.RotateRight,
        FlipToolbarButton => ToolbarButtonIds.Flip,
        SettingsToolbarButton => ToolbarButtonIds.Settings,
        GoogleMapsToolbarButton => ToolbarButtonIds.GoogleMaps,
        BingMapsToolbarButton => ToolbarButtonIds.BingMaps,
        PrintToolbarButton => ToolbarButtonIds.Print,
        TopMostToolbarButton => ToolbarButtonIds.TopMost,
        AutoFitToolbarButton => ToolbarButtonIds.AutoFit,
        LoopingToolbarButton => ToolbarButtonIds.Looping,
        ScrollToolbarButton => ToolbarButtonIds.Scroll,
        SideBySideToolbarButton => ToolbarButtonIds.SideBySide,
        GalleryToolbarButton => ToolbarButtonIds.Gallery,
        ImageInfoToolbarButton => ToolbarButtonIds.ImageInfo,
        ResizeToolbarButton => ToolbarButtonIds.Resize,
        BatchToolbarButton => ToolbarButtonIds.Batch,
        CropToolbarButton => ToolbarButtonIds.Crop,
        CompareToolbarButton => ToolbarButtonIds.Compare,
        EffectsToolbarButton => ToolbarButtonIds.Effects,
        CopyFileToolbarButton => ToolbarButtonIds.CopyFile,
        CopyImageToolbarButton => ToolbarButtonIds.CopyImage,
        DuplicateFileToolbarButton => ToolbarButtonIds.DuplicateFile,
        ShowInFolderToolbarButton => ToolbarButtonIds.ShowInFolder,
        RecycleToolbarButton => ToolbarButtonIds.Recycle,
        DeletePermanentlyToolbarButton => ToolbarButtonIds.DeletePermanently,
        SaveToolbarButton => ToolbarButtonIds.Save,
        SaveAsToolbarButton => ToolbarButtonIds.SaveAs,
        SaveAsPdfToolbarButton => ToolbarButtonIds.SaveAsPdf,
        PanoramaToolbarButton => ToolbarButtonIds.Panorama,
        DividerToolbarButton => ToolbarButtonIds.Divider,
        _ => null
    };
}

/// <param name="Target">The element under the pointer when it was released.</param>
/// <param name="Position">The release point, relative to the top level.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ToolbarButtonDrop(IInputElement? Target, Point Position);
