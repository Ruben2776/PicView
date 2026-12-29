using Avalonia.Controls;
using Avalonia.Input;
using PicView.Core.DragAndDrop;

namespace PicView.Avalonia.Interfaces;

/// <summary>
/// Implemented by the <see cref="PicView.Core.IPlatform.IPlatformSpecificService"/> of a platform that runs a Gallery
/// Item Drag itself, as Avalonia's drag and drop cannot show an image at the pointer.
/// </summary>
public interface IGalleryItemDragger
{
    /// <summary>
    /// How many pixels the drag's image needs for each device-independent pixel.
    /// </summary>
    /// <param name="window">The window the item is dragged out of.</param>
    double ImageScalingFor(Window window) => window.RenderScaling;

    /// <summary>
    /// Drags a copy of a file out of PicView, until it is dropped or the drag is cancelled. Called on the UI thread,
    /// while the mouse button is down.
    /// </summary>
    /// <param name="window">The window the item is dragged out of.</param>
    /// <param name="press">The press of the mouse button that the drag began with.</param>
    /// <param name="path">The full path of the file.</param>
    /// <param name="image">The image to show at the pointer, or null when the item has none yet.</param>
    /// <returns>False when the drag could not start, so Avalonia's is used, which shows no image.</returns>
    Task<bool> TryDragAsync(Window window, PointerPressedEventArgs press, string path, DragImage? image);
}
