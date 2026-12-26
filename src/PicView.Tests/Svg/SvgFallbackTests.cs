using Avalonia.Media.Imaging;
using PicView.Avalonia.Svg;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Core.Svg;
using PicView.Core.ViewModels;

namespace PicView.Tests.Svg;

[Collection("Sequential")]
public class SvgFallbackTests : IDisposable
{
    internal const string FilterAndTextSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"50\" viewBox=\"0 0 100 50\">" +
        "<defs><filter id=\"b\"><feGaussianBlur stdDeviation=\"1\"/></filter></defs>" +
        "<rect x=\"10\" y=\"10\" width=\"30\" height=\"30\" fill=\"red\" filter=\"url(#b)\"/>" +
        "<text x=\"50\" y=\"30\" font-size=\"20\" fill=\"black\">Hi</text></svg>";

    private readonly List<string> _tempFiles = [];

    public SvgFallbackTests() => SetDefaults();

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(100u, 50u, 20.48)]
    [InlineData(3000u, 1000u, 1.0)]
    [InlineData(10000u, 100u, 0.8192)]
    public void Scale_ReachesMinLongSideWithinCap(uint w, uint h, double expected) =>
        Assert.Equal(expected, SvgFallback.Scale(w, h), 4);

    [AvaloniaFact]
    public void Render_FilterAndText_ShowsPixelsAtSvgSize()
    {
        using var bitmap = SvgFallback.Render(WriteTemp(FilterAndTextSvg), 100, 50);
        Assert.NotNull(bitmap);
        Assert.Equal(2048, bitmap.PixelSize.Width);
        Assert.Equal(100, bitmap.Size.Width, 1);
        Assert.Equal(50, bitmap.Size.Height, 1);
        Assert.True(HasVisiblePixel(bitmap));
        Assert.Equal(0, AlphaAt(bitmap, 0, 0));
    }

    [AvaloniaFact]
    public void RenderThumb_Svg_IsRequestedHeight()
    {
        using var bitmap = SvgFallback.RenderThumb(WriteTemp(FilterAndTextSvg), 100, 50, 120);
        Assert.NotNull(bitmap);
        Assert.Equal(new global::Avalonia.PixelSize(240, 120), bitmap.PixelSize);
        // 96 DPI like every other thumbnail, so its size is its pixel size
        Assert.Equal(120, bitmap.Size.Height, 1);
        Assert.True(HasVisiblePixel(bitmap));
        Assert.Equal(0, AlphaAt(bitmap, 0, 0));
    }

    [AvaloniaFact]
    public void RenderThumb_UnknownSvgHeight_IsRequestedHeight()
    {
        using var bitmap = SvgFallback.RenderThumb(WriteTemp(FilterAndTextSvg), 0, 0, 120);
        Assert.NotNull(bitmap);
        Assert.Equal(120, bitmap.PixelSize.Height);
    }

    [AvaloniaFact]
    public void RenderThumb_NotAnSvg_ReturnsNull() =>
        Assert.Null(SvgFallback.RenderThumb(WriteTemp("not svg"), 10, 10, 120));

    [AvaloniaFact]
    public void RenderThumb_VeryWideSvg_CapsLongSide()
    {
        // A few bytes can ask for any size: at height 200 this divider would be 400,000 pixels wide
        const string divider = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20000\" height=\"10\">" +
                               "<rect width=\"20000\" height=\"10\" fill=\"red\"/></svg>";

        using var bitmap = SvgFallback.RenderThumb(WriteTemp(divider), 20000, 10, 200);

        Assert.NotNull(bitmap);
        Assert.Equal(SvgFallback.MinLongSide, bitmap.PixelSize.Width);
    }

    [AvaloniaFact]
    public void Render_NotAnSvg_ReturnsNull() => Assert.Null(SvgFallback.Render(WriteTemp("not svg"), 10, 10));

    [AvaloniaFact]
    public void RenderShown_SvgDrawingWithFile_RendersAtTheSvgsSize()
    {
        var file = WriteTemp(FilterAndTextSvg);
        var tab = CreateTab(new ImageModel { Image = Drawing(), FileInfo = file, ImageType = ImageType.Svg });

        using var bitmap = SvgFallback.RenderShown(tab);

        Assert.NotNull(bitmap);
        Assert.Equal(100, bitmap.Size.Width, 1);
        Assert.Equal(50, bitmap.Size.Height, 1);
        Assert.Equal(2048, bitmap.PixelSize.Width);
    }

    [AvaloniaFact]
    public void RenderShown_PastedSvg_RendersFromItsSourcePath()
    {
        var file = WriteTemp(FilterAndTextSvg);
        var tab = CreateTab(new ImageModel { Image = Drawing(), SvgSourcePath = file.FullName, ImageType = ImageType.Svg });

        using var bitmap = SvgFallback.RenderShown(tab);

        Assert.NotNull(bitmap);
    }

    [AvaloniaFact]
    public void RenderShown_SourceFileGone_ReturnsNull()
    {
        var file = WriteTemp(FilterAndTextSvg);
        var tab = CreateTab(new ImageModel { Image = Drawing(), SvgSourcePath = file.FullName, ImageType = ImageType.Svg });
        file.Delete();

        Assert.Null(SvgFallback.RenderShown(tab));
    }

    [AvaloniaTheory]
    [InlineData(double.NaN, 50)]
    [InlineData(100, double.NaN)]
    [InlineData(0, 50)]
    [InlineData(100, 0)]
    [InlineData(double.PositiveInfinity, 50)]
    [InlineData(100, double.PositiveInfinity)]
    public void RenderShown_DrawingWithoutASize_ReturnsNull(double width, double height)
    {
        var file = WriteTemp(FilterAndTextSvg);
        var drawing = new SvgDrawing(width, height, new SvgGroup(null, 1, null, []));
        var tab = CreateTab(new ImageModel { Image = drawing, FileInfo = file, ImageType = ImageType.Svg });

        Assert.Null(SvgFallback.RenderShown(tab));
    }

    [AvaloniaFact]
    public void RenderShown_Bitmap_ReturnsNull()
    {
        var file = WriteTemp(FilterAndTextSvg);
        using var shown = new WriteableBitmap(new global::Avalonia.PixelSize(4, 3), new global::Avalonia.Vector(96, 96),
            global::Avalonia.Platform.PixelFormat.Bgra8888, global::Avalonia.Platform.AlphaFormat.Premul);
        var tab = CreateTab(new ImageModel { Image = shown, FileInfo = file, ImageType = ImageType.Bitmap });

        Assert.Null(SvgFallback.RenderShown(tab));
    }

    internal static SvgDrawing Drawing() => new(100, 50, new SvgGroup(null, 1, null, []));

    internal static TabViewModel CreateTab(ImageModel model)
    {
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = new TabViewModel(vm);
        tab.DisplaySingleImage(model, SingleImageType.Clipboard, "Svg");
        return tab;
    }

    private FileInfo WriteTemp(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return new FileInfo(path);
    }

    private static byte[] Pixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(buffer, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new global::Avalonia.PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        return buffer;
    }

    private static bool HasVisiblePixel(Bitmap bitmap)
    {
        var pixels = Pixels(bitmap);
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static byte AlphaAt(Bitmap bitmap, int x, int y) => Pixels(bitmap)[(y * bitmap.PixelSize.Width + x) * 4 + 3];
}
