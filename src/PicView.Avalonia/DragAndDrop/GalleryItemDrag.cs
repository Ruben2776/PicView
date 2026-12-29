using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using PicView.Avalonia.Interfaces;
using PicView.Core.DebugTools;
using PicView.Core.DragAndDrop;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.DragAndDrop;

/// <summary>
/// The Gallery Item Drag: takes a copy of a Gallery Item's file to the folder or app it is dropped on, with the item's
/// image at the pointer.
/// </summary>
public static class GalleryItemDrag
{
    /// <summary>
    /// The longest side of the image at the pointer, in device-independent pixels. A smaller image is not enlarged.
    /// </summary>
    private const double MaxImageLength = 200;

    /// <summary>
    /// How much of the image at the pointer covers what is below it, from 0 to 1. Windows shows no more than 0.75.
    /// </summary>
    private const double ImageOpacity = 0.7;

    /// <summary>
    /// How far the pointer has to move with the button down for a press to become a drag, in device-independent pixels.
    /// </summary>
    internal const double StartDistance = 5;

    static GalleryItemDrag()
    {
        // Every window, whichever of its controls takes drops. It comes after the control's own handlers
        DragDrop.DragEnterEvent.AddClassHandler<TopLevel>(RefuseOwnDrag, RoutingStrategies.Bubble, true);
        DragDrop.DragOverEvent.AddClassHandler<TopLevel>(RefuseOwnDrag, RoutingStrategies.Bubble, true);
        DragDrop.DropEvent.AddClassHandler<TopLevel>(RefuseOwnDrag, RoutingStrategies.Bubble, true);
    }

    /// <summary>
    /// Whether an item is being dragged. PicView's own windows ignore a drag that comes while it is.
    /// </summary>
    public static bool IsRunning { get; private set; }

    /// <summary>
    /// Drags a copy of a Gallery Item's file until it is dropped or the drag is cancelled. Does nothing when the file is
    /// gone. Called on the UI thread, while the mouse button is down.
    /// </summary>
    /// <param name="window">The window the item is in.</param>
    /// <param name="press">The press of the mouse button that the drag began with.</param>
    /// <param name="path">The full path of the item's file.</param>
    /// <param name="thumbnail">The control that shows the item's image.</param>
    internal static async Task RunAsync(Window window, PointerPressedEventArgs press, string path, Image thumbnail)
    {
        if (IsRunning || !File.Exists(path))
        {
            return;
        }

        IsRunning = true;
        try
        {
            if ((Application.Current?.DataContext as CoreViewModel)?.PlatformService is IGalleryItemDragger dragger)
            {
                var image = thumbnail.Source is { } source
                    ? MakeImage(source, GrabPoint(thumbnail, press), dragger.ImageScalingFor(window))
                    : null;
                if (await dragger.TryDragAsync(window, press, path, image).ConfigureAwait(true))
                {
                    return;
                }
            }

            await DragWithoutImageAsync(window, press, path).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(GalleryItemDrag), nameof(RunAsync), ex);
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Drags a copy of a file with Avalonia's own drag and drop, which shows only a cursor.
    /// </summary>
    /// <inheritdoc cref="IGalleryItemDragger.TryDragAsync"/>
    public static async Task DragWithoutImageAsync(Window window, PointerPressedEventArgs press, string path)
    {
        var file = await window.StorageProvider.TryGetFileFromPathAsync(path).ConfigureAwait(true);
        if (file is null)
        {
            return;
        }

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateFile(file));
        await DragDrop.DoDragDropAsync(press, transfer, DragDropEffects.Copy).ConfigureAwait(true);
    }

    /// <summary>
    /// Makes the see-through image that follows the pointer: all of <paramref name="source"/>, in its own proportions.
    /// </summary>
    /// <param name="source">The item's image.</param>
    /// <param name="grab">Where the pointer holds it, from 0 to 1 each way.</param>
    /// <param name="scaling">How many pixels make up one device-independent pixel.</param>
    /// <returns>The image, or null when <paramref name="source"/> has no size.</returns>
    internal static unsafe DragImage? MakeImage(IImage source, Point grab, double scaling)
    {
        // The size of a bitmap depends on its DPI, which a photo sets as it likes
        var size = source is Bitmap bitmap ? bitmap.PixelSize.ToSize(1) : source.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return null;
        }

        var fit = Math.Min(1, MaxImageLength / Math.Max(size.Width, size.Height));
        var width = PixelLength(size.Width * fit, scaling);
        var height = PixelLength(size.Height * fit, scaling);
        using var target = new RenderTargetBitmap(new PixelSize(width, height));
        using (var context = target.CreateDrawingContext())
        using (context.PushOpacity(ImageOpacity))
        using (context.PushRenderOptions(new RenderOptions
                   { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
        {
            context.DrawImage(source, new Rect(source.Size), new Rect(0, 0, width, height));
        }

        var pixels = new byte[width * height * 4];
        fixed (byte* start = pixels)
        {
            target.CopyPixels(new PixelRect(target.PixelSize), (nint)start, pixels.Length, width * 4);
        }

        if (target.Format == PixelFormat.Rgba8888)
        {
            SwapRedAndBlue(pixels);
        }

        return new DragImage(pixels, width, height, HotSpot(grab.X, width), HotSpot(grab.Y, height), scaling);
    }

    // A whole number of device-independent pixels first, so the length is a multiple of a whole scaling
    private static int PixelLength(double length, double scaling) =>
        (int)Math.Round(Math.Max(1, Math.Round(length)) * scaling);

    private static int HotSpot(double grab, int length) => Math.Clamp((int)(grab * length), 0, length - 1);

    private static void SwapRedAndBlue(Span<byte> pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }
    }

    // Where the press is within the whole image, from 0 to 1 each way. An item may show only the middle of it
    private static Point GrabPoint(Image thumbnail, PointerPressedEventArgs press)
    {
        var bounds = thumbnail.Bounds.Size;
        var drawn = thumbnail.Stretch.CalculateSize(bounds, thumbnail.Source!.Size, thumbnail.StretchDirection);
        if (drawn.Width <= 0 || drawn.Height <= 0)
        {
            return new Point(0.5, 0.5);
        }

        var at = press.GetPosition(thumbnail);
        return new Point(
            (at.X + (drawn.Width - bounds.Width) / 2) / drawn.Width,
            (at.Y + (drawn.Height - bounds.Height) / 2) / drawn.Height);
    }

    private static void RefuseOwnDrag(TopLevel window, DragEventArgs e)
    {
        if (IsRunning)
        {
            e.DragEffects = DragDropEffects.None;
        }
    }
}
