using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.Exif;
using PicView.Core.ImageDecoding;

namespace PicView.Core.FileSorting;

/// <summary>
/// Reads the date taken of an image from its EXIF data, the date the Date field shows when Follow System Sorting is
/// off (ADR-0052). A file with no EXIF date takes its creation time instead, so the two are one timeline.
/// </summary>
public sealed class ExifFileDates : IFileDateSource
{
    // What the file system reports for a file that does not exist.
    private static readonly DateTime MissingFileTime = DateTime.FromFileTimeUtc(0);

    /// <summary>
    /// The EXIF date taken of the image at <paramref name="path"/>, as UTC: the EXIF value is local time, as EXIF
    /// carries no zone. Else the creation time of the file, as UTC, <see cref="DateTime.MinValue"/> when it is missing.
    /// </summary>
    /// <returns>Null only when the file's times cannot be read.</returns>
    public DateTime? DateOf(string path)
    {
        if (TakenOf(path) is { } taken)
        {
            return DateTime.SpecifyKind(taken, DateTimeKind.Local).ToUniversalTime();
        }

        try
        {
            var created = File.GetCreationTimeUtc(path);
            return created == MissingFileTime ? DateTime.MinValue : created;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Containers hold an image without being one, and ImageMagick only throws on them, so they have no EXIF date
    private static DateTime? TakenOf(string path)
    {
        if (ImageSizeReader.IsContainer(Path.GetExtension(path.AsSpan())))
        {
            return null;
        }

        try
        {
            using var magick = new MagickImage();
            ImageSizeReader.Ping(magick, path);
            return ExifReader.GetDateTaken(magick.GetExifProfile());
        }
        catch (Exception e)
        {
            // Not an image, a file gone or locked meanwhile: the creation time stands in for it
            DebugHelper.LogDebug(nameof(ExifFileDates), nameof(TakenOf), e);
            return null;
        }
    }
}
