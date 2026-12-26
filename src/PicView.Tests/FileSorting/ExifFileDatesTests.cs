using ImageMagick;
using PicView.Core.FileSorting;
using PicView.Tests.Metadata;

namespace PicView.Tests.FileSorting;

/// <summary>
/// The EXIF date taken of an image, with the creation time as its fallback, as the Date field takes it when Follow
/// System Sorting is off (ADR-0052).
/// </summary>
public sealed class ExifFileDatesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PicViewExifFileDatesTests_" + Guid.NewGuid());

    public ExifFileDatesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private static readonly DateTime Created = new(2019, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    // A JPEG with the given EXIF date taken, or none; its creation time is set to Created
    private string WriteJpeg(string name, string? dateTaken)
    {
        var path = Path.Combine(_folder, name);
        using var image = new MagickImage(MagickColors.CornflowerBlue, 8, 8)
        {
            Format = MagickFormat.Jpeg
        };
        if (dateTaken is not null)
        {
            var profile = new ExifProfile();
            profile.SetValue(ExifTag.DateTimeOriginal, dateTaken);
            image.SetProfile(profile);
        }

        image.Write(path);
        File.SetCreationTimeUtc(path, Created);
        return path;
    }

    private string WriteDng(string name, string? dateTaken)
    {
        var path = Path.Combine(_folder, name);
        DngTestFile.Write(path, dateTaken);
        File.SetCreationTimeUtc(path, Created);
        return path;
    }

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, content);
        File.SetCreationTimeUtc(path, Created);
        return path;
    }

    [Fact]
    public void DateOf_JpegWithAnExifDate_IsThatDateAsUtc_TakenAsLocalTime()
    {
        var path = WriteJpeg("taken.jpg", "2020:05:06 07:08:09");

        var date = new ExifFileDates().DateOf(path);

        Assert.Equal(new DateTime(2020, 5, 6, 7, 8, 9, DateTimeKind.Local).ToUniversalTime(), date);
    }

    [Fact]
    public void DateOf_JpegWithoutAnExifDate_IsItsCreationTimeAsUtc()
    {
        var path = WriteJpeg("untaken.jpg", null);

        Assert.Equal(Created, new ExifFileDates().DateOf(path));
    }

    [Fact]
    public void DateOf_NotAnImage_IsItsCreationTimeAsUtc()
    {
        var path = WriteFile("notes.jpg", "not an image at all");

        Assert.Equal(Created, new ExifFileDates().DateOf(path));
    }

    [Fact]
    public void DateOf_Container_IsItsCreationTimeAsUtc_WithoutPinging()
    {
        var path = WriteFile("photo.b64", "aGVsbG8=");

        Assert.Equal(Created, new ExifFileDates().DateOf(path));
    }

    [Fact]
    public void DateOf_WebPWithExifChunkDate_IsThatDate()
    {
        var path = SdTestFiles.WriteWebPWithExif(profile =>
            profile.SetValue(ExifTag.DateTimeOriginal, "2021:02:03 04:05:06"));
        try
        {
            File.SetCreationTimeUtc(path, Created);

            var date = new ExifFileDates().DateOf(path);

            Assert.Equal(DateTime.SpecifyKind(new DateTime(2021, 2, 3, 4, 5, 6), DateTimeKind.Local).ToUniversalTime(),
                date);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DateOf_CameraRawWithADate_IsThatDateAsUtc_TakenAsLocalTime()
    {
        var path = WriteDng("taken.dng", "2019:07:14 15:16:17");

        var date = new ExifFileDates().DateOf(path);

        Assert.Equal(new DateTime(2019, 7, 14, 15, 16, 17, DateTimeKind.Local).ToUniversalTime(), date);
    }

    [Fact]
    public void DateOf_CameraRawWithoutADate_IsItsCreationTimeAsUtc()
    {
        var path = WriteDng("untaken.dng", null);

        Assert.Equal(Created, new ExifFileDates().DateOf(path));
    }

    [Fact]
    public void DateOf_PngWithoutExif_IsItsCreationTime()
    {
        var path = Path.Combine(_folder, "plain.png");
        using (var image = new MagickImage(MagickColors.CornflowerBlue, 8, 8) { Format = MagickFormat.Png })
        {
            image.Write(path);
        }

        File.SetCreationTimeUtc(path, Created);

        Assert.Equal(Created, new ExifFileDates().DateOf(path));
    }

    [Fact]
    public void DateOf_MissingFile_IsMinValue()
    {
        var path = Path.Combine(_folder, "gone.jpg");

        Assert.Equal(DateTime.MinValue, new ExifFileDates().DateOf(path));
    }
}
