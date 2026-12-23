using ImageMagick;
using PicView.Core.Exif;

namespace PicView.Core.Metadata;

/// <summary>
/// What Image Information needs of a file that only a ping of it can answer, read by <see cref="MetadataReader"/>.
/// It carries the raw image facts; the fallbacks between them and the profile's tags are the caller's.
/// </summary>
/// <param name="Profile">The Exif profile: the image's own, a WebP's EXIF chunk, or one mapped from its attributes.</param>
/// <param name="Comment">The decoded Exif UserComment.</param>
/// <param name="ImageComment">The image's comment attribute, such as the JPEG COM segment.</param>
/// <param name="Format">The format the ping reports, from the bytes rather than the extension.</param>
/// <param name="DensityX">The horizontal density the ping reports (<c>Density.X</c>), not the profile's XResolution.</param>
/// <param name="DensityY">The vertical density the ping reports (<c>Density.Y</c>), not the profile's YResolution.</param>
/// <param name="Depth">The bit depth per channel the ping reports, not the displayed bit depth, which is three times
/// it when the profile has no BitsPerSample.</param>
/// <param name="Orientation">The image's orientation, which some formats keep outside the Exif profile; its codes are
/// the Exif codes, <see cref="ExifOrientation.None"/> when it has none.</param>
/// <param name="AiMetadata">The AI Metadata stored in the file, not the one hidden in its pixels.</param>
/// <param name="IsExifWritable">Whether <see cref="ExifWriter"/> can write the file's Exif: it writes
/// <paramref name="Format"/>, and the file is not animated, as a write keeps one frame.</param>
/// <param name="IsStealthCandidate">Whether the pixels are worth scanning for hidden AI Metadata.</param>
/// <param name="HasFile">Whether the file existed and was pinged.</param>
public sealed record MetadataSnapshot(
    ExifProfile? Profile,
    string? Comment,
    string? ImageComment,
    MagickFormat? Format,
    double DensityX,
    double DensityY,
    uint Depth,
    ExifOrientation Orientation,
    SdMetadata? AiMetadata,
    bool IsExifWritable,
    bool IsStealthCandidate,
    bool HasFile)
{
    /// <summary>The snapshot of no file: every member null, zero or false.</summary>
    public static MetadataSnapshot None { get; } =
        new(null, null, null, null, 0, 0, 0, ExifOrientation.None, null, false, false, false);
}
