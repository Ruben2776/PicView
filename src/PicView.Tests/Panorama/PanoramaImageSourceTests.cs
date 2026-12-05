using ImageMagick;
using PicView.Avalonia.Panorama;
using PicView.Core.Panorama;

namespace PicView.Tests.Panorama;

public class PanoramaImageSourceTests
{
    private static string WritePhoto(uint width, uint height, MagickColor color)
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview-panorama-{Guid.NewGuid():N}.jpg");
        using var image = new MagickImage(color, width, height);
        image.Format = MagickFormat.Jpeg;
        image.Quality = 85;
        image.Write(path);
        return path;
    }

    [Fact]
    public void Load_StitchedPhoto_ReadsPixelsAndMapping()
    {
        var path = WritePhoto(2048, 1024, MagickColors.MediumSeaGreen);
        try
        {
            var info = PanoramaDetector.TryDetect(2048, 1024);
            Assert.NotNull(info);

            using var source = PanoramaImageSource.Load(info, new FileInfo(path));

            Assert.NotNull(source);
            Assert.Equal(2048, source.Mapping.ImageWidth);
            Assert.Equal(1024, source.Mapping.ImageHeight);
            Assert.Equal(2048 * 1024 * 4, source.Pixels.Length);
            Assert.True(source.Mapping.WrapsHorizontally);

            // Every pixel is opaque BGRA of the flat color the photo was written with
            Assert.Equal(0xFF, source.Pixels[3]);
            for (var i = 4; i < source.Pixels.Length; i += 4)
            {
                Assert.Equal(source.Pixels[0], source.Pixels[i]);
                Assert.Equal(0xFF, source.Pixels[i + 3]);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_SphereWiderThanMaximum_ScalesDown()
    {
        var path = WritePhoto(5000, 2500, MagickColors.SlateBlue);
        try
        {
            var info = PanoramaDetector.TryDetect(5000, 2500);
            Assert.NotNull(info);

            using var source = PanoramaImageSource.Load(info, new FileInfo(path));

            Assert.NotNull(source);
            Assert.Equal(4096, source.Mapping.ImageWidth);
            Assert.Equal(2048, source.Mapping.ImageHeight);
            Assert.Equal(4096u, source.Info.FullWidth);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_MissingFile_ReturnsNull() =>
        Assert.Null(PanoramaImageSource.Load(
            new PanoramaInfo
            {
                Source = PanoramaSource.AspectRatio,
                Width = 2048,
                Height = 1024,
                FullWidth = 2048,
                FullHeight = 1024
            },
            new FileInfo(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.jpg"))));

    [Fact]
    public void Dispose_AfterLoad_ClearsPixels()
    {
        var path = WritePhoto(2048, 1024, MagickColors.Black);
        try
        {
            var info = PanoramaDetector.TryDetect(2048, 1024);
            Assert.NotNull(info);

            var source = PanoramaImageSource.Load(info, new FileInfo(path));
            Assert.NotNull(source);
            source.Dispose();

            Assert.All(source.Pixels, value => Assert.Equal(0, value));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
