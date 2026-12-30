using PicView.Core.IPlatform;

namespace PicView.Core.WindowsNT.FileHandling;

/// <inheritdoc />
public sealed class Win32ImageClipboard : IImageClipboard
{
    public bool SetImage(IntPtr bgra, int width, int height, ReadOnlySpan<byte> png) =>
        Win32Clipboard.SetImage(bgra, width, height, png);
}
