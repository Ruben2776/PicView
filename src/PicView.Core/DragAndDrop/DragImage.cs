namespace PicView.Core.DragAndDrop;

/// <summary>
/// The image that follows the pointer during a Gallery Item Drag, as a platform's own drag code takes it.
/// </summary>
/// <param name="Pixels">Blue, green, red and alpha of each pixel, a byte each, row by row without gaps. The colors are
/// multiplied by the alpha.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="HotSpotX">Where the pointer holds the image, in pixels from its left.</param>
/// <param name="HotSpotY">Where the pointer holds the image, in pixels from its top.</param>
/// <param name="Scaling">How many pixels of the image make up one device-independent pixel.</param>
public sealed record DragImage(byte[] Pixels, int Width, int Height, int HotSpotX, int HotSpotY, double Scaling);
