using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.Exif;
using PicView.Core.ImageDecoding;

namespace PicView.Core.Metadata;

/// <summary>
/// Reads the metadata of an image file from one ping: the full read Image Information shows, the Exif profile on its
/// own, and the date taken the Date order sorts by.
/// </summary>
public static class MetadataReader
{
    /// <summary>
    /// Reads the metadata of <paramref name="file"/>.
    /// </summary>
    /// <returns><see cref="MetadataSnapshot.None"/> for no file, a missing one, a container, or one that fails to
    /// read.</returns>
    public static MetadataSnapshot Read(FileInfo? file)
    {
        if (file is not { Exists: true } || ImageSizeReader.IsContainer(file.Extension))
        {
            return MetadataSnapshot.None;
        }

        try
        {
            using var magick = new MagickImage();
            var profile = PingProfile(magick, file);

            // Read UserComment before any other EXIF tag. Magick.NET normalizes the
            // profile byte order on first access, which legacy Unicode decoding needs.
            var comment = ExifReader.GetUserComment(profile);

            var format = magick.Format;
            var orientation = ExifOrientationHelper.GetImageOrientation(magick);
            var imageComment = magick.GetAttribute("comment");
            var aiMetadata = SdMetadataReader.Read(file, comment, imageComment);

            return new MetadataSnapshot(
                profile,
                comment,
                imageComment,
                format,
                magick.Density.X,
                magick.Density.Y,
                magick.Depth,
                orientation,
                aiMetadata,
                ExifWriter.CanWrite(format) && !IsAnimated(file, format),
                aiMetadata is null && IsStealthCandidate(file),
                HasFile: true);
        }
        catch (Exception e)
        {
            // Not an image, or a file gone or locked meanwhile: nothing of the image shown before stays
            DebugHelper.LogDebug(nameof(MetadataReader), nameof(Read), e);
            return MetadataSnapshot.None;
        }
    }

    /// <summary>
    /// Reads only the Exif profile of <paramref name="file"/>.
    /// </summary>
    /// <returns>Null when the file has no Exif, is a container, or cannot be read.</returns>
    public static ExifProfile? ReadExifProfile(FileInfo file)
    {
        if (ImageSizeReader.IsContainer(file.Extension))
        {
            return null;
        }

        try
        {
            using var magick = new MagickImage();
            var profile = PingProfile(magick, file);

            // A file without Exif can still get an empty profile, mapped from attributes that hold no Exif. Reading
            // the values also parses a file's own profile here, inside the try
            return profile?.Values.Any() == true ? profile : null;
        }
        catch (Exception e)
        {
            // Not an image, or a file gone or locked meanwhile
            DebugHelper.LogDebug(nameof(MetadataReader), nameof(ReadExifProfile), e);
            return null;
        }
    }

    /// <summary>
    /// Reads the Exif date taken of the image at <paramref name="path"/>, as the local time Exif carries.
    /// </summary>
    /// <returns>Null when the image has no date taken or cannot be read.</returns>
    public static DateTime? ReadDateTaken(string path)
    {
        try
        {
            return ReadExifProfile(new FileInfo(path)) is { } profile ? ExifReader.GetDateTaken(profile) : null;
        }
        catch (Exception e)
        {
            // A path or a profile that cannot be parsed: the caller falls back to the creation time
            DebugHelper.LogDebug(nameof(MetadataReader), nameof(ReadDateTaken), e);
            return null;
        }
    }

    /// <summary>
    /// Pings <paramref name="file"/> into <paramref name="magick"/> and finds its Exif profile. Containers, which
    /// ImageMagick only throws on, are the caller's to skip.
    /// </summary>
    /// <exception cref="MagickException">The file could not be read as an image.</exception>
    private static ExifProfile? PingProfile(MagickImage magick, FileInfo file)
    {
        ImageSizeReader.Ping(magick, file.FullName);

        if (magick.GetExifProfile() is ExifProfile profile)
        {
            return profile;
        }

        // Ping does not give a WebP's profile, which is read from its EXIF chunk instead of decoding the pixels
        if (magick.Format is MagickFormat.WebP && WebPExifReader.ReadProfile(file) is { } webPProfile)
        {
            return webPProfile;
        }

        // Formats such as camera RAW keep their metadata in attributes rather than a profile
        return MagickAttributeExifMapper.Map(magick);
    }

    /// <summary>
    /// Whether the PNG or WebP <paramref name="file"/> is animated. Of the formats whose Exif is written, a JPEG never is.
    /// </summary>
    private static bool IsAnimated(FileInfo file, MagickFormat format)
    {
        if (format is MagickFormat.WebP)
        {
            return ImageAnalyzer.IsAnimated(file);
        }

        if (format is not MagickFormat.Png)
        {
            return false;
        }

        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        return ImageAnalyzer.IsAnimatedPng(stream);
    }

    /// <summary>
    /// Stealth pnginfo only survives in lossless formats -- a JPEG re-encode destroys the low
    /// bits it lives in -- so scanning anything else is wasted work. Goes by the extension, not the format.
    /// </summary>
    private static bool IsStealthCandidate(FileInfo file) =>
        file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
        file.Extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
}
