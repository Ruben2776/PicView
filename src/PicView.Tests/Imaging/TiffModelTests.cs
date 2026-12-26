using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using ImageMagick;
using PicView.Avalonia.ImageHandling;
using PicView.Core.ImageDecoding;

namespace PicView.Tests.Imaging;

/// <summary>
/// A TIFF's model holds a bitmap for each page. Navigating to the file shows the page, and opening it shows the model's
/// image, so both have to be the same picture: upright and in sRGB.
/// </summary>
public class TiffModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.TiffModelTests.{Guid.NewGuid():N}");

    public TiffModelTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [AvaloniaTheory]
    [InlineData("plain")]
    [InlineData("turned")]
    [InlineData("mirrored")]
    [InlineData("adobe-rgb")]
    [InlineData("gray")]
    [InlineData("transparent")]
    [InlineData("sixteen-bit")]
    [InlineData("cmyk")]
    public void GetImageModel_EachKindOfTiff_ItsPageIsTheDecodedImage(string kind)
    {
        using var source = Gradient();
        switch (kind)
        {
            case "turned":
                source.Orientation = Orientation.RightTop;
                break;
            case "mirrored":
                source.Orientation = Orientation.TopRight;
                break;
            case "adobe-rgb":
                source.SetProfile(ColorProfiles.AdobeRGB1998);
                break;
            case "gray":
                source.ColorType = ColorType.Grayscale;
                break;
            case "transparent":
                source.Alpha(AlphaAction.Set);
                source.Evaluate(Channels.Alpha, EvaluateOperator.Multiply, 0.5);
                break;
            case "sixteen-bit":
                source.Depth = 16;
                break;
            case "cmyk":
                source.ColorSpace = ColorSpace.CMYK;
                break;
        }

        var file = Write(source);
        using var decoded = GetImage.GetNonStandardBitmap(file)!;

        using var model = GetImageModel.GetImageModelSync(file);

        Assert.Equal(ImageType.Bitmap, model.ImageType);
        Assert.Equal(1, model.TiffNavigation!.PageCount);
        var page = Assert.IsAssignableFrom<Bitmap>(Assert.Single(model.TiffNavigation.Pages!));
        // The file is decoded once: a second bitmap of the first page would never be shown
        Assert.Same(page, model.Image);
        Assert.Equal((decoded.PixelSize, decoded.Format, decoded.AlphaFormat),
            (page.PixelSize, page.Format, page.AlphaFormat));
        Assert.Equal((uint)decoded.PixelSize.Width, model.PixelWidth);
        Assert.Equal((uint)decoded.PixelSize.Height, model.PixelHeight);
        Assert.Equal(ReadPixels(decoded), ReadPixels(page));
    }

    [AvaloniaFact]
    public void GetImageModel_SeveralPages_KeepsThemInOrderEachUpright()
    {
        using var pages = new MagickImageCollection();
        pages.Add(new MagickImage(MagickColors.Red, 60, 40));
        pages.Add(new MagickImage(MagickColors.Lime, 60, 40) { Orientation = Orientation.RightTop });
        pages.Add(new MagickImage(MagickColors.Blue, 30, 20));
        var path = Path.Combine(_directory, "pages.tif");
        pages.Write(path, MagickFormat.Tiff);

        using var model = GetImageModel.GetImageModelSync(new FileInfo(path));

        var tiff = model.TiffNavigation!;
        Assert.Equal((3, 0), (tiff.PageCount, tiff.CurrentPage));
        var bitmaps = tiff.Pages!.Cast<Bitmap>().ToArray();
        Assert.Same(bitmaps[0], model.Image);
        Assert.Equal([new PixelSize(60, 40), new PixelSize(40, 60), new PixelSize(30, 20)],
            bitmaps.Select(static bitmap => bitmap.PixelSize));
        // Blue, green, red and alpha of each page's first pixel
        Assert.Equal([0, 0, 255, 255], ReadPixels(bitmaps[0])[..4]);
        Assert.Equal([0, 255, 0, 255], ReadPixels(bitmaps[1])[..4]);
        Assert.Equal([255, 0, 0, 255], ReadPixels(bitmaps[2])[..4]);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetImageModel_PanoramaShapedTiff_IsAPanoramaByItsUprightSize(bool isTurned)
    {
        // Stored on its side, it is 2:1 only once upright
        using var source = isTurned
            ? new MagickImage(MagickColors.Teal, 800, 1600) { Orientation = Orientation.RightTop }
            : new MagickImage(MagickColors.Teal, 1600, 800);

        using var model = GetImageModel.GetImageModelSync(Write(source));

        Assert.Equal((1600u, 800u), (model.PixelWidth, model.PixelHeight));
        Assert.NotNull(model.Panorama);
    }

    [AvaloniaFact]
    public void GetImageModel_LaterPageDamaged_StillShowsTheFirst()
    {
        using var pages = new MagickImageCollection();
        for (var i = 0; i < 2; i++)
        {
            var page = Gradient();
            page.Settings.Compression = CompressionMethod.LZW;
            pages.Add(page);
        }

        var path = Path.Combine(_directory, "damaged.tif");
        pages.Write(path, MagickFormat.Tiff);
        // The second page's pixels lie just ahead of its directory, which the first one's links to
        var bytes = File.ReadAllBytes(path);
        var first = BitConverter.ToInt32(bytes, 4);
        var second = BitConverter.ToInt32(bytes, first + 2 + 12 * BitConverter.ToUInt16(bytes, first));
        var pixels = first + (second - first) / 3;
        Array.Fill(bytes, (byte)0xFF, pixels, (second - first) / 3);
        File.WriteAllBytes(path, bytes);

        using var model = GetImageModel.GetImageModelSync(new FileInfo(path));

        Assert.Equal(ImageType.Bitmap, model.ImageType);
        Assert.Equal(new PixelSize(61, 37), Assert.IsAssignableFrom<Bitmap>(model.Image).PixelSize);
        Assert.Null(model.TiffNavigation);
    }

    [AvaloniaFact]
    public async Task GetImageModel_NotATiffInside_IsInvalid()
    {
        var path = Path.Combine(_directory, "broken.tif");
        await File.WriteAllTextAsync(path, "not an image", TestContext.Current.CancellationToken);

        using var model = GetImageModel.GetImageModelSync(new FileInfo(path));

        Assert.Equal(ImageType.Invalid, model.ImageType);
        Assert.Null(model.Image);
    }

    private FileInfo Write(MagickImage image)
    {
        var path = Path.Combine(_directory, "image.tif");
        image.Write(path, MagickFormat.Tiff);
        return new FileInfo(path);
    }

    // Different in every corner, so a turn or a mirror shows
    private static MagickImage Gradient()
    {
        const int width = 61;
        const int height = 37;
        var pixels = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 3;
                pixels[i] = (byte)(x * 4);
                pixels[i + 1] = (byte)(y * 6);
                pixels[i + 2] = (byte)(255 - (x + y) * 2);
            }
        }

        var image = new MagickImage();
        image.ReadPixels(pixels, new PixelReadSettings(width, height, StorageType.Char, PixelMapping.RGB));
        return image;
    }

    private static byte[] ReadPixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), pixels.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        return pixels;
    }
}
