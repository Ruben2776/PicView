using ImageMagick;
using PicView.Core.Exif;
using PicView.Core.ImageDecoding;
using PicView.Core.Metadata;
using PicView.Tests.Metadata;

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

    // Every tag is written the way Remove metadata is, so none of them may replace a drawing by a bitmap either
    [Fact]
    public async Task SetExifRating_Svg_ReturnsFalseAndKeepsTheFile()
    {
        var file = new FileInfo(Path.Combine(_directory, "drawing.svg"));
        await File.WriteAllTextAsync(file.FullName,
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"><rect width=\"40\" height=\"20\"/></svg>",
            TestContext.Current.CancellationToken);
        var before = File.ReadAllBytes(file.FullName);

        Assert.False(await ExifWriter.SetExifRatingAsync(file, 3));

        Assert.Equal(before, File.ReadAllBytes(file.FullName));
    }

    // An encode writes one image, so the other frames or pages would be gone
    [Theory]
    [InlineData(MagickFormat.Gif)]
    [InlineData(MagickFormat.WebP)]
    [InlineData(MagickFormat.Tiff)]
    public async Task RemoveImageMetaData_SeveralFrames_ReturnsFalseAndKeepsTheFile(MagickFormat format)
    {
        var file = CreateFrames(format);
        var before = File.ReadAllBytes(file.FullName);

        Assert.False(await ExifWriter.RemoveImageMetaData(file));

        Assert.Equal(before, File.ReadAllBytes(file.FullName));
    }

    // ImageMagick reads only the still image of an animated PNG, so its frame count does not tell
    [Fact]
    public async Task RemoveImageMetaData_AnimatedPng_ReturnsFalseAndKeepsTheFile()
    {
        var file = new FileInfo(Path.Combine(_directory, "animated.png"));
        AnimatedTestFiles.WritePng(file.FullName, "a cat");
        var before = File.ReadAllBytes(file.FullName);

        Assert.False(await ExifWriter.RemoveImageMetaData(file));

        Assert.Equal(before, File.ReadAllBytes(file.FullName));
    }

    // Formats Image Information does not edit, but whose metadata an encode does remove without losing the image
    [Theory]
    [InlineData(MagickFormat.Gif)]
    [InlineData(MagickFormat.Tiff)]
    [InlineData(MagickFormat.Avif)]
    public async Task RemoveImageMetaData_OneFrame_IsWritten(MagickFormat format) =>
        Assert.True(await ExifWriter.RemoveImageMetaData(CreateImage(format)));

    private FileInfo CreateFrames(MagickFormat format)
    {
        var path = Path.Combine(_directory, $"frames-{Guid.NewGuid():N}.{format.ToString().ToLowerInvariant()}");
        using var frames = new MagickImageCollection();
        frames.Add(new MagickImage(MagickColors.Red, 8, 8) { AnimationDelay = 20 });
        frames.Add(new MagickImage(MagickColors.Blue, 8, 8) { AnimationDelay = 20 });
        frames.Write(path, format);
        return new FileInfo(path);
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
