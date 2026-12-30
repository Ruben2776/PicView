namespace PicView.Core.IPlatform;

/// <summary>
/// Puts an image on this platform's clipboard as finished data, which stays there after PicView has exited.
/// </summary>
public interface IImageClipboard
{
    /// <summary>
    /// Replaces what the clipboard holds with an image. Can be called on any thread.
    /// </summary>
    /// <param name="bgra">The pixels, 4 bytes each and top row first, with no padding between the rows.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="png">The same image as a PNG file.</param>
    /// <returns>Whether the clipboard holds the image.</returns>
    bool SetImage(IntPtr bgra, int width, int height, ReadOnlySpan<byte> png);
}
