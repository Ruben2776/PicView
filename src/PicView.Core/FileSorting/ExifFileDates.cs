using PicView.Core.Metadata;

namespace PicView.Core.FileSorting;

/// <summary>
/// Reads the date taken of an image, the date the Date field shows when Follow System Sorting is off (ADR-0052). It
/// reads what Image Information shows, WebP and RAW included. A file with no date taken takes its creation time
/// instead, so the two are one timeline.
/// </summary>
public sealed class ExifFileDates : IFileDateSource
{
    // What the file system reports for a file that does not exist.
    private static readonly DateTime MissingFileTime = DateTime.FromFileTimeUtc(0);

    /// <summary>
    /// The date taken of the image at <paramref name="path"/>, as UTC: the EXIF value is local time, as EXIF
    /// carries no zone. Else the creation time of the file, as UTC, <see cref="DateTime.MinValue"/> when it is missing.
    /// </summary>
    /// <returns>Null only when the file's times cannot be read.</returns>
    public DateTime? DateOf(string path)
    {
        if (MetadataReader.ReadDateTaken(path) is { } taken)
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
}
