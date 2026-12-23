using ImageMagick;

namespace PicView.Core.ImageDecoding;

/// <summary>
/// Reads and writes image files asynchronously by path. ImageMagick goes by the extension there, and takes an
/// <c>.apng</c> for a video, which it hands to an FFmpeg program. It is a PNG, so that is named here.
/// </summary>
internal static class MagickFile
{
    public static Task ReadAsync(MagickImage image, string path, CancellationToken cancellationToken = default) =>
        IsApng(path)
            ? image.ReadAsync(path, MagickFormat.Png, cancellationToken)
            : image.ReadAsync(path, cancellationToken);

    /// <summary>Writes the image in the format of the extension of <paramref name="path"/>.</summary>
    public static Task WriteAsync(MagickImage image, string path, CancellationToken cancellationToken = default) =>
        IsApng(path)
            ? image.WriteAsync(path, MagickFormat.Png, cancellationToken)
            : image.WriteAsync(path, cancellationToken);

    private static bool IsApng(string path) =>
        Path.GetExtension(path.AsSpan()).Equals(".apng", StringComparison.OrdinalIgnoreCase);
}
