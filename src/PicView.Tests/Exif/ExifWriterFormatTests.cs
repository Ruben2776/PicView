using ImageMagick;
using PicView.Core.Exif;
using PicView.Core.ImageDecoding;
using PicView.Core.Metadata;

namespace PicView.Tests.Exif;

[Collection("Sequential")]
public class ExifWriterFormatTests : IDisposable
{
    private readonly string _directory =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"picview-canwrite-{Guid.NewGuid():N}")).FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Cleaning up the temp directory is best effort
        }
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public void CanWrite_WritableFormat_IsTrue(MagickFormat f) => Assert.True(ExifWriter.CanWrite(f));

    [Theory]
    [InlineData(MagickFormat.Heic)]
    [InlineData(MagickFormat.Heif)]
    [InlineData(MagickFormat.Dng)]
    [InlineData(MagickFormat.Cr2)]
    [InlineData(MagickFormat.Nef)]
    [InlineData(MagickFormat.Avif)]
    [InlineData(MagickFormat.Jxl)]
    [InlineData(MagickFormat.Gif)]
    [InlineData(MagickFormat.Tiff)]
    public void CanWrite_OtherFormat_IsFalse(MagickFormat f) => Assert.False(ExifWriter.CanWrite(f));

    [Fact]
    public void CanWrite_Null_IsFalse() => Assert.False(ExifWriter.CanWrite(null));

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task AddComment_WritableFormat_ReadsBack(MagickFormat format)
    {
        var file = CreateImage(format);

        Assert.True(await ExifWriter.AddComment(file, "round trip"));

        Assert.Equal("round trip", MetadataReader.Read(file).Comment);
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task SetExifRating_WritableFormat_ReadsBack(MagickFormat format)
    {
        var file = CreateImage(format);

        Assert.True(await ExifWriter.SetExifRatingAsync(file, 3));

        Assert.Equal((ushort)3, ReadProfile(file)?.GetValue(ExifTag.Rating)?.Value);
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task CanWrite_AliasThePingReports(MagickFormat format)
    {
        var file = CreateImage(format);
        await ExifWriter.AddComment(file, "round trip");

        using var magick = new MagickImage();
        ImageSizeReader.Ping(magick, file.FullName);

        Assert.True(ExifWriter.CanWrite(magick.Format), $"{format} pinged as {magick.Format}");
    }

    private FileInfo CreateImage(MagickFormat format)
    {
        var path = Path.Combine(_directory, $"image-{Guid.NewGuid():N}.{format.ToString().ToLowerInvariant()}");
        using var image = new MagickImage(MagickColors.White, 8, 8);
        image.Format = format;
        image.Write(path);
        return new FileInfo(path);
    }

    private static IExifProfile? ReadProfile(FileInfo file)
    {
        using var image = new MagickImage(file.FullName);
        return image.GetExifProfile() ?? WebPExifReader.ReadProfile(file);
    }
}
