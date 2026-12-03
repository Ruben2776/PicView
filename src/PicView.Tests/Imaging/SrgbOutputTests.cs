using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ImageMagick;
using PicView.Avalonia.ImageHandling;
using PicView.Core.Icc;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.Imaging;

[Collection("Sequential")]
public class SrgbOutputTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.SrgbOutputTests.{Guid.NewGuid():N}");

    public SrgbOutputTests()
    {
        SetDefaults();
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        ColorTransforms.Current = ColorTransform.None;
        Directory.Delete(_directory, recursive: true);
    }

    [AvaloniaFact]
    public void For_NoTransform_ReturnsTheShownBitmap()
    {
        var (tab, file) = CreateTab(ColorTransform.None);
        var shown = (Bitmap)tab.Model.Image!;

        var result = SrgbOutput.For(tab, shown, out var owned);

        Assert.Same(shown, result);
        Assert.False(owned);
        shown.Dispose();
    }

    [AvaloniaFact]
    public void For_AdobeRgbTarget_ReturnsTheDefaultDecode()
    {
        var target = AdobeRgbTarget();
        var (tab, file) = CreateTab(target);
        var shown = (Bitmap)tab.Model.Image!;
        ColorTransforms.Current = target;

        var result = SrgbOutput.For(tab, shown, out var owned);

        Assert.NotSame(shown, result);
        Assert.True(owned);
        using var expected = GetImage.GetSkBitmap(file, ColorTransform.None);
        Assert.NotNull(expected);
        Assert.NotEqual(ReadPremulBgra(shown), ReadPremulBgra(result));
        Assert.Equal(ReadPremulBgra(expected), ReadPremulBgra(result));
        result.Dispose();
        shown.Dispose();
    }

    [AvaloniaFact]
    public void For_DecodedWithATargetThatIsNoLongerOn_StillReturnsTheDefaultDecode()
    {
        // A tab whose image was decoded before the target was turned off, and not decoded again since
        var (tab, file) = CreateTab(AdobeRgbTarget());
        var shown = (Bitmap)tab.Model.Image!;
        ColorTransforms.Current = ColorTransform.None;

        var result = SrgbOutput.For(tab, shown, out var owned);

        Assert.True(owned);
        using var expected = GetImage.GetSkBitmap(file, ColorTransform.None);
        Assert.Equal(ReadPremulBgra(expected!), ReadPremulBgra(result));
        result.Dispose();
        shown.Dispose();
    }

    [AvaloniaFact]
    public void For_DecodedWithoutATargetThatIsOnNow_ReturnsTheShownBitmap()
    {
        // Decoded before the target was turned on: its pixels are sRGB already
        var (tab, _) = CreateTab(ColorTransform.None);
        var shown = (Bitmap)tab.Model.Image!;
        ColorTransforms.Current = AdobeRgbTarget();

        var result = SrgbOutput.For(tab, shown, out var owned);

        Assert.Same(shown, result);
        Assert.False(owned);
        shown.Dispose();
    }

    [AvaloniaFact]
    public void For_StandIn_ReturnsTheShownBitmap()
    {
        var (tab, _) = CreateTab(AdobeRgbTarget());
        ColorTransforms.Current = AdobeRgbTarget();
        using var standIn = new WriteableBitmap(new PixelSize(4, 4), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);

        var result = SrgbOutput.For(tab, standIn, out var owned);

        Assert.Same(standIn, result);
        Assert.False(owned);
        (tab.Model.Image as IDisposable)?.Dispose();
    }

    [AvaloniaFact]
    public void For_TiffSecondPage_ReturnsThatPageInSrgb()
    {
        var gradient = CreateGradient();
        var path = Path.Combine(_directory, "pages.tif");
        using (var pages = new MagickImageCollection())
        {
            pages.Add(new MagickImage(gradient));
            var second = new MagickImage(gradient);
            second.Flop();
            pages.Add(second);
            pages.Write(path, MagickFormat.Tiff);
        }

        var file = new FileInfo(path);
        var target = AdobeRgbTarget();
        var shownModel = GetImageModel.GetImageModelSync(file, transform: target);
        var shown = (Bitmap)shownModel.TiffNavigation!.Pages![1];
        shownModel.TiffNavigation.CurrentPage = 1;
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = new TabViewModel(vm) { Model = shownModel };
        tab.Image.Value = shown;
        ColorTransforms.Current = target;

        // Turning to a page makes it the model's Image
        shownModel.Image = shown;
        var result = SrgbOutput.For(tab, shown, out var owned);

        Assert.True(owned);
        Assert.NotSame(shown, result);
        using var expectedPages = new MagickImageCollection(path);
        using var expected = expectedPages[1].ToWriteableBitmap();
        Assert.Equal(ReadPremulBgra(expected), ReadPremulBgra(result));
        result.Dispose();
        foreach (var page in shownModel.TiffNavigation.Pages)
        {
            (page as IDisposable)?.Dispose();
        }
    }

    private (TabViewModel Tab, FileInfo File) CreateTab(ColorTransform decodedWith)
    {
        var path = Path.Combine(_directory, "gradient.png");
        using (var image = new MagickImage(CreateGradient()))
        {
            image.Write(path);
        }

        var file = new FileInfo(path);
        var model = GetImageModel.GetImageModelSync(file, transform: decodedWith);
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = new TabViewModel(vm) { Model = model };
        tab.Image.Value = (Bitmap)model.Image!;
        return (tab, file);
    }

    private string CreateGradient()
    {
        const int width = 61;
        const int height = 37;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                pixels[i] = (byte)(x * 4);
                pixels[i + 1] = (byte)(y * 6);
                pixels[i + 2] = (byte)((x + y) * 2);
                pixels[i + 3] = byte.MaxValue;
            }
        }

        using var image = new MagickImage();
        image.ReadPixels(pixels, new PixelReadSettings(width, height, StorageType.Char, PixelMapping.RGBA));
        var path = Path.Combine(_directory, $"source-{Guid.NewGuid():N}.png");
        image.Write(path);
        return path;
    }

    private static ColorTransform AdobeRgbTarget() =>
        new(new IccProfile(ColorProfiles.AdobeRGB1998.ToByteArray(), IccDataColorSpace.Rgb, "Adobe RGB"), null);

    private static byte[] ReadPremulBgra(Bitmap bitmap)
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

        var isRgba = bitmap.Format == PixelFormat.Rgba8888;
        Assert.True(isRgba || bitmap.Format == PixelFormat.Bgra8888, $"Unexpected format {bitmap.Format}");
        for (var i = 0; i < pixels.Length && isRgba; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }

        return pixels;
    }
}
